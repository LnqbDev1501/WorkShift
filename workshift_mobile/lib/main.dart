import 'package:flutter/material.dart';
import 'services/auth/auth_service.dart';
import 'services/core/api_client.dart';
import 'services/core/realtime_service.dart';
import 'theme/app_colors.dart';
import 'theme/app_theme.dart';
import 'views/auth/login_view.dart';
import 'views/home/home_view.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(const WorkShiftApp());
}

class WorkShiftApp extends StatefulWidget {
  const WorkShiftApp({super.key});

  @override
  State<WorkShiftApp> createState() => _WorkShiftAppState();
}

class _WorkShiftAppState extends State<WorkShiftApp> {
  bool _isRedirectingToLogin = false;

  @override
  void initState() {
    super.initState();
    ApiClient().onSessionExpired = _handleSessionExpired;
  }

  void _handleSessionExpired() {
    if (_isRedirectingToLogin) return;
    _isRedirectingToLogin = true;

    RealtimeService.instance.disconnect();

    WidgetsBinding.instance.addPostFrameCallback((_) {
      final navigator = rootNavigatorKey.currentState;
      if (navigator != null) {
        navigator.pushAndRemoveUntil(
          MaterialPageRoute(builder: (_) => const LoginView()),
          (route) => false,
        );
      }

      final messenger = rootScaffoldMessengerKey.currentState;
      messenger?.showSnackBar(
        const SnackBar(
          content: Text('Your session has expired. Please sign in again.'),
          backgroundColor: AppColors.error,
          behavior: SnackBarBehavior.floating,
        ),
      );

      _isRedirectingToLogin = false;
    });
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'WorkShift',
      debugShowCheckedModeBanner: false,
      navigatorKey: rootNavigatorKey,
      scaffoldMessengerKey: rootScaffoldMessengerKey,
      theme: AppTheme.lightTheme,
      home: const _SessionGate(),
    );
  }
}

class _SessionGate extends StatefulWidget {
  const _SessionGate();

  @override
  State<_SessionGate> createState() => _SessionGateState();
}

class _SessionGateState extends State<_SessionGate> {
  final AuthService _authService = AuthService();
  late final Future<Map<String, dynamic>?> _sessionFuture;

  @override
  void initState() {
    super.initState();
    _sessionFuture = _authService.restoreSession();
  }

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<Map<String, dynamic>?>(
      future: _sessionFuture,
      builder: (context, snapshot) {
        if (snapshot.connectionState != ConnectionState.done) {
          return const Scaffold(
            backgroundColor: AppColors.background,
            body: Center(
              child: CircularProgressIndicator(color: AppColors.primary),
            ),
          );
        }

        final user = snapshot.data;
        if (user != null) {
          return HomeView(userName: user['fullName']?.toString());
        }
        return const LoginView();
      },
    );
  }
}
