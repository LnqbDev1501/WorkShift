import 'dart:async';
import 'dart:convert';
import 'dart:developer';

import 'package:flutter/foundation.dart';
import 'package:dio/dio.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Central HTTP Client for connecting to ASP.NET Core Backend
class ApiClient {
  static final ApiClient _instance = ApiClient._internal();
  factory ApiClient() => _instance;

  late final Dio dio;
  late final Dio _refreshDio;
  Completer<bool>? _refreshCompleter;

  static const String tokenKey = 'access_token';
  static const String refreshTokenKey = 'refresh_token';
  static const String expiresAtKey = 'access_token_expires_at';
  static const String userProfileKey = 'user_profile';

  /// Callback invoked when refresh token is rejected/expired (401/403)
  VoidCallback? onSessionExpired;

  static const String _configuredBaseUrl = String.fromEnvironment(
    'API_BASE_URL',
  );

  static String get defaultBaseUrl {
    if (_configuredBaseUrl.trim().isNotEmpty) {
      return _normalizeBaseUrl(_configuredBaseUrl);
    }
    return !kIsWeb && defaultTargetPlatform == TargetPlatform.android
        ? 'http://10.0.2.2:5267'
        : 'http://localhost:5267';
  }

  // static String get defaultBaseUrl {
  //   if (_configuredBaseUrl.trim().isNotEmpty) {
  //     return _normalizeBaseUrl(_configuredBaseUrl);
  //   }

  //   return 'https://linguini-unselect-science.ngrok-free.dev';
  // }
  // static String get defaultBaseUrl {
  //   if (_configuredBaseUrl.trim().isNotEmpty) {
  //     return _normalizeBaseUrl(_configuredBaseUrl);
  //   }

  //   return 'https://munificent-undisconnectedly-adrianne.ngrok-free.dev';
  // }

  static String _normalizeBaseUrl(String value) {
    final normalized = value.trim().replaceFirst(RegExp(r'/+$'), '');
    final uri = Uri.tryParse(normalized);
    if (uri == null ||
        !uri.hasAuthority ||
        uri.host.isEmpty ||
        (uri.scheme != 'http' && uri.scheme != 'https') ||
        uri.hasQuery ||
        uri.hasFragment) {
      throw ArgumentError.value(
        value,
        'baseUrl',
        'Expected an HTTP or HTTPS URL',
      );
    }
    return normalized;
  }

  String get baseUrl => dio.options.baseUrl;

  ApiClient._internal() {
    final baseOptions = BaseOptions(
      baseUrl: defaultBaseUrl.trim(),
      connectTimeout: const Duration(seconds: 15),
      receiveTimeout: const Duration(seconds: 15),
      headers: {
        'Content-Type': 'application/json',
        'Accept': 'application/json',
        'ngrok-skip-browser-warning': 'true',
      },
    );

    dio = Dio(baseOptions);
    _refreshDio = Dio(baseOptions);

    // Auto-attach Bearer Token & refresh proactively when expiring soon
    dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (options, handler) async {
          if (!_isAuthEndpoint(options.path)) {
            final token = await ensureValidAccessToken();
            if (token != null && token.isNotEmpty) {
              options.headers['Authorization'] = 'Bearer $token';
            }
          }

          log('🌐 [HTTP ${options.method}] ${options.uri}');
          return handler.next(options);
        },
        onResponse: (response, handler) {
          log('[HTTP ${response.statusCode}] ${response.requestOptions.path}');
          return handler.next(response);
        },
        onError: (DioException error, handler) async {
          final statusCode = error.response?.statusCode;
          final path = error.requestOptions.path;
          log('[HTTP $statusCode] $path');

          final alreadyRetried = error.requestOptions.extra['_retried'] == true;
          if (statusCode == 401 && !alreadyRetried && !_isAuthEndpoint(path)) {
            final sentAuth = error.requestOptions.headers['Authorization']
                ?.toString();
            final latestToken = await getToken();

            // If another concurrent request already rotated the token, retry directly without refreshing again
            if (latestToken != null &&
                latestToken.isNotEmpty &&
                sentAuth != 'Bearer $latestToken') {
              error.requestOptions.extra['_retried'] = true;
              error.requestOptions.headers['Authorization'] =
                  'Bearer $latestToken';
              try {
                final retryResponse = await dio.fetch(error.requestOptions);
                return handler.resolve(retryResponse);
              } on DioException catch (retryError) {
                return handler.next(retryError);
              }
            }

            final refreshed = await _refreshSession();
            if (refreshed) {
              final newToken = await getToken();
              if (newToken != null && newToken.isNotEmpty) {
                error.requestOptions.extra['_retried'] = true;
                error.requestOptions.headers['Authorization'] =
                    'Bearer $newToken';
                try {
                  final retryResponse = await dio.fetch(error.requestOptions);
                  return handler.resolve(retryResponse);
                } on DioException catch (retryError) {
                  return handler.next(retryError);
                }
              }
            }
          }

          return handler.next(error);
        },
      ),
    );
  }

  static bool _isAuthEndpoint(String path) =>
      path.toLowerCase().contains('/api/auth/');

  // Update base URL dynamically if needed
  void setBaseUrl(String newUrl) {
    final normalized = _normalizeBaseUrl(newUrl);
    dio.options.baseUrl = normalized;
    _refreshDio.options.baseUrl = normalized;
  }

  // Token & session management
  Future<void> saveSession({
    required String accessToken,
    required String refreshToken,
    required int expiresIn,
    Map<String, dynamic>? userProfile,
  }) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(tokenKey, accessToken);
    if (refreshToken.isNotEmpty) {
      await prefs.setString(refreshTokenKey, refreshToken);
    }
    final validSeconds = expiresIn > 0 ? expiresIn : 3600;
    final expiresAt = DateTime.now()
        .toUtc()
        .add(Duration(seconds: validSeconds))
        .toIso8601String();
    await prefs.setString(expiresAtKey, expiresAt);

    if (userProfile != null) {
      await prefs.setString(userProfileKey, jsonEncode(userProfile));
    }
  }

  Future<void> saveToken(String token) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(tokenKey, token);
  }

  Future<void> clearToken() async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(tokenKey);
    await prefs.remove(refreshTokenKey);
    await prefs.remove(expiresAtKey);
    await prefs.remove(userProfileKey);
  }

  Future<String?> getToken() async {
    final prefs = await SharedPreferences.getInstance();
    return prefs.getString(tokenKey);
  }

  Future<String?> getRefreshToken() async {
    final prefs = await SharedPreferences.getInstance();
    return prefs.getString(refreshTokenKey);
  }

  Future<bool> hasStoredSession() async {
    final prefs = await SharedPreferences.getInstance();
    final refreshToken = prefs.getString(refreshTokenKey);
    final accessToken = prefs.getString(tokenKey);
    return (refreshToken != null && refreshToken.isNotEmpty) ||
        (accessToken != null && accessToken.isNotEmpty);
  }

  /// Returns a valid access token, proactively refreshing if it expires within 1 minute.
  Future<String?> ensureValidAccessToken() async {
    final prefs = await SharedPreferences.getInstance();
    final accessToken = prefs.getString(tokenKey);
    final refreshToken = prefs.getString(refreshTokenKey);
    final expiresAtRaw = prefs.getString(expiresAtKey);

    if ((accessToken == null || accessToken.isEmpty) &&
        (refreshToken == null || refreshToken.isEmpty)) {
      return null;
    }

    final expiresAt = expiresAtRaw != null
        ? DateTime.tryParse(expiresAtRaw)?.toUtc()
        : null;
    final needsRefresh =
        accessToken == null ||
        accessToken.isEmpty ||
        expiresAt == null ||
        DateTime.now().toUtc().isAfter(
          expiresAt.subtract(const Duration(minutes: 1)),
        );

    if (!needsRefresh) {
      return accessToken;
    }

    if (refreshToken == null || refreshToken.isEmpty) {
      return accessToken;
    }

    final refreshed = await _refreshSession();
    if (refreshed) {
      return await getToken();
    }

    // If refresh failed due to network error while token hasn't expired yet, keep token
    if (expiresAt != null && DateTime.now().toUtc().isBefore(expiresAt)) {
      return accessToken;
    }
    return null;
  }

  /// Single-flight token refresh matching Web's SemaphoreSlim pattern.
  Future<bool> _refreshSession() async {
    if (_refreshCompleter != null) {
      return await _refreshCompleter!.future;
    }

    final completer = Completer<bool>();
    _refreshCompleter = completer;

    try {
      final prefs = await SharedPreferences.getInstance();
      final refreshToken = prefs.getString(refreshTokenKey);
      if (refreshToken == null || refreshToken.trim().isEmpty) {
        await clearToken();
        completer.complete(false);
        return false;
      }

      log('🔄 [Auth] Refreshing access token...');
      final response = await _refreshDio.post(
        '/api/auth/refresh',
        data: {'refreshToken': refreshToken},
      );

      final data = response.data;
      if (data is! Map) {
        completer.complete(false);
        return false;
      }

      final newAccessToken = data['accessToken']?.toString() ?? '';
      final newRefreshToken = data['refreshToken']?.toString() ?? '';
      final newExpiresIn = (data['expiresIn'] as num?)?.toInt() ?? 3600;

      if (newAccessToken.isEmpty) {
        completer.complete(false);
        return false;
      }

      final userProfile = <String, dynamic>{
        'userId': data['userId']?.toString() ?? '',
        'email': data['email']?.toString() ?? '',
        'fullName': data['fullName']?.toString() ?? '',
        'role': data['role']?.toString() ?? '',
      };

      await saveSession(
        accessToken: newAccessToken,
        refreshToken: newRefreshToken.isNotEmpty
            ? newRefreshToken
            : refreshToken,
        expiresIn: newExpiresIn,
        userProfile: userProfile,
      );

      log(
        '✅ [Auth] Access token refreshed successfully (expiresIn=${newExpiresIn}s)',
      );
      completer.complete(true);
      return true;
    } on DioException catch (e) {
      final status = e.response?.statusCode;
      log('❌ [Auth] Refresh token failed (status=$status): ${e.message}');
      if (status == 400 || status == 401 || status == 403) {
        await clearToken();
        onSessionExpired?.call();
      }
      completer.complete(false);
      return false;
    } catch (e) {
      log('❌ [Auth] Unexpected refresh error: $e');
      completer.complete(false);
      return false;
    } finally {
      _refreshCompleter = null;
    }
  }

  // HTTP Helper Methods
  Future<Response> get(
    String path, {
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      return await dio.get(path, queryParameters: queryParameters);
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  Future<Response> post(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      return await dio.post(path, data: data, queryParameters: queryParameters);
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  Future<Response> put(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      return await dio.put(path, data: data, queryParameters: queryParameters);
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  Future<Response> delete(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      return await dio.delete(
        path,
        data: data,
        queryParameters: queryParameters,
      );
    } on DioException catch (e) {
      throw _handleError(e);
    }
  }

  // Parse error messages from ASP.NET Core ProblemDetails or exceptions
  String _handleError(DioException error) {
    if (error.type == DioExceptionType.connectionTimeout ||
        error.type == DioExceptionType.receiveTimeout) {
      return 'Connection timed out. Please try again.';
    }

    if (error.type == DioExceptionType.connectionError) {
      return 'Cannot connect to server. Check your network or server URL.';
    }

    final response = error.response;
    if (response != null) {
      final data = response.data;

      // 1. Extract message from Map response (handles both Map<String, dynamic> and Map<dynamic, dynamic>)
      if (data is Map) {
        if (data['message'] != null &&
            data['message'].toString().trim().isNotEmpty) {
          return data['message'].toString().trim();
        }
        if (data['detail'] != null &&
            data['detail'].toString().trim().isNotEmpty) {
          return data['detail'].toString().trim();
        }
        if (data['error'] != null &&
            data['error'].toString().trim().isNotEmpty) {
          return data['error'].toString().trim();
        }
        if (data['errors'] != null && data['errors'] is Map) {
          final errMap = data['errors'] as Map;
          final firstList = errMap.values.isNotEmpty
              ? errMap.values.first
              : null;
          if (firstList is List && firstList.isNotEmpty) {
            return firstList.first.toString().trim();
          }
        }
        if (data['title'] != null &&
            data['title'].toString().trim().isNotEmpty) {
          return data['title'].toString().trim();
        }
      }

      // 2. Extract message if data is plain text
      if (data is String &&
          data.trim().isNotEmpty &&
          !data.trim().startsWith('<!DOCTYPE html')) {
        return data.trim();
      }

      switch (response.statusCode) {
        case 400:
          return 'Bad request. Please verify your data and try again.';
        case 401:
          return 'Session expired. Please log in again.';
        case 403:
          return 'You do not have permission to perform this action.';
        case 404:
          return 'Requested resource not found.';
        case 500:
          return 'Internal server error. Please try again later.';
      }
    }

    if (error.error != null) {
      final errStr = error.error.toString();
      if (errStr.contains('FormatException')) {
        return 'Invalid server response or URL format.';
      }
      return errStr;
    }

    return error.message ?? 'An unexpected error occurred.';
  }
}
