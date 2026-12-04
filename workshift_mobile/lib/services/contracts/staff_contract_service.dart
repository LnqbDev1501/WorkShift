import 'dart:typed_data';
import 'package:dio/dio.dart';
import '../../models/contracts/staff_contract_model.dart';
import '../core/api_client.dart';

/// Dịch vụ kết nối API Server cho các chức năng Hợp đồng lao động của Staff
class StaffContractService {
  final ApiClient _apiClient = ApiClient();

  /// Lấy danh sách hợp đồng của nhân viên (hỗ trợ tìm kiếm & lọc)
  Future<List<StaffContractListItemModel>> getMyContracts({
    String? status,
    String? search,
    DateTime? startDateFrom,
    DateTime? startDateTo,
  }) async {
    try {
      final queryParams = <String, dynamic>{};
      if (status != null && status.trim().isNotEmpty && status != 'ALL') {
        queryParams['status'] = status.trim();
      }
      if (search != null && search.trim().isNotEmpty) {
        queryParams['search'] = search.trim();
      }
      if (startDateFrom != null) {
        queryParams['startDateFrom'] =
            '${startDateFrom.year.toString().padLeft(4, '0')}-${startDateFrom.month.toString().padLeft(2, '0')}-${startDateFrom.day.toString().padLeft(2, '0')}';
      }
      if (startDateTo != null) {
        queryParams['startDateTo'] =
            '${startDateTo.year.toString().padLeft(4, '0')}-${startDateTo.month.toString().padLeft(2, '0')}-${startDateTo.day.toString().padLeft(2, '0')}';
      }

      final response = await _apiClient.get(
        '/api/staff/contracts',
        queryParameters: queryParams.isNotEmpty ? queryParams : null,
      );

      if (response.data != null && response.data is List) {
        return (response.data as List)
            .map(
              (e) => StaffContractListItemModel.fromJson(
                e as Map<String, dynamic>,
              ),
            )
            .toList();
      }
      return [];
    } on DioException catch (e) {
      throw _extractErrorMessage(
        e,
        'Failed to load employment contracts',
      );
    } catch (e) {
      throw e.toString();
    }
  }

  /// Lấy chi tiết hợp đồng lao động theo ID
  Future<StaffContractDetailModel> getMyContractById(int contractId) async {
    try {
      final response = await _apiClient.get('/api/staff/contracts/$contractId');
      if (response.data != null && response.data is Map<String, dynamic>) {
        return StaffContractDetailModel.fromJson(
          response.data as Map<String, dynamic>,
        );
      }
      throw 'Contract data not found.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to load contract details');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Chấp nhận / Ký hợp đồng lao động (Accept Employment Contract)
  Future<StaffContractDetailModel> acceptContract(int contractId) async {
    try {
      final response = await _apiClient.post(
        '/api/staff/contracts/$contractId/accept',
      );
      if (response.data != null && response.data is Map<String, dynamic>) {
        return StaffContractDetailModel.fromJson(
          response.data as Map<String, dynamic>,
        );
      }
      throw 'No response received from server.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to sign contract');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Gửi yêu cầu thay đổi / điều chỉnh thông tin hợp đồng (Submit Contract Change Request)
  Future<StaffContractChangeRequestModel> submitChangeRequest({
    required int contractId,
    String? staffComment,
    required List<ContractChangeRequestItemInputModel> items,
  }) async {
    try {
      final response = await _apiClient.post(
        '/api/staff/contracts/$contractId/change-requests',
        data: {
          'requestType': 'CHANGE_REQUEST',
          if (staffComment != null && staffComment.trim().isNotEmpty)
            'staffComment': staffComment.trim(),
          'items': items.map((e) => e.toJson()).toList(),
        },
      );

      if (response.data != null && response.data is Map<String, dynamic>) {
        return StaffContractChangeRequestModel.fromJson(
          response.data as Map<String, dynamic>,
        );
      }
      throw 'No response received from server.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to submit contract change request');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Lấy danh sách các yêu cầu thay đổi của hợp đồng (GET /api/staff/contracts/{id}/change-requests)
  Future<List<StaffContractChangeRequestModel>> getMyContractChangeRequests(
    int contractId,
  ) async {
    try {
      final response = await _apiClient.get(
        '/api/staff/contracts/$contractId/change-requests',
      );
      if (response.data != null && response.data is List) {
        return (response.data as List)
            .map(
              (e) => StaffContractChangeRequestModel.fromJson(
                e as Map<String, dynamic>,
              ),
            )
            .toList();
      }
      return [];
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to load change request history');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Lấy tất cả yêu cầu thay đổi hợp đồng từ tất cả hợp đồng của nhân viên
  Future<List<StaffContractChangeRequestModel>>
  getAllMyContractChangeRequests() async {
    try {
      final contracts = await getMyContracts();
      if (contracts.isEmpty) return [];

      final allRequests = <StaffContractChangeRequestModel>[];
      for (final c in contracts) {
        try {
          final list = await getMyContractChangeRequests(c.contractId);
          final enriched = list.map(
            (cr) => cr.copyWith(
              contractNumber: c.contractNumber,
              employeePosition: c.employeePosition,
              branchName: c.branchName,
            ),
          );
          allRequests.addAll(enriched);
        } catch (_) {}
      }

      allRequests.sort((a, b) => b.createdAt.compareTo(a.createdAt));
      return allRequests;
    } catch (e) {
      throw e.toString();
    }
  }

  /// Lấy dữ liệu file PDF (binary bytes) để xem trước hoặc tải về
  Future<Uint8List> getPdfBytes(
    int contractId, {
    bool isDownload = false,
  }) async {
    try {
      final endpoint = isDownload
          ? '/api/staff/contracts/$contractId/pdf/download'
          : '/api/staff/contracts/$contractId/pdf';

      final response = await _apiClient.dio.get<List<int>>(
        endpoint,
        options: Options(responseType: ResponseType.bytes),
      );

      if (response.data != null) {
        return Uint8List.fromList(response.data!);
      }
      throw 'Failed to download PDF file.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to download contract PDF');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Lấy danh sách vị trí công việc hoạt động từ hệ thống (DB)
  Future<List<String>> getActivePositions() async {
    try {
      final response = await _apiClient.get(
        '/api/staff/contracts/active-positions',
      );
      if (response.data != null && response.data is List) {
        return (response.data as List)
            .map((e) => e.toString().trim())
            .where((s) => s.isNotEmpty)
            .toList();
      }
      return [];
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to load active positions');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Lấy danh sách phụ lục của hợp đồng (Contract Addendums)
  Future<List<StaffContractAddendumModel>> getMyAddendums(int contractId) async {
    try {
      final response = await _apiClient.get(
        '/api/staff/contracts/$contractId/addendums',
      );
      if (response.data != null && response.data is List) {
        return (response.data as List)
            .map(
              (e) => StaffContractAddendumModel.fromJson(
                e as Map<String, dynamic>,
              ),
            )
            .toList();
      }
      return [];
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to load contract addendums');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Staff đồng ý phụ lục hợp đồng
  Future<StaffContractAddendumModel> acceptAddendum(int addendumId) async {
    try {
      final response = await _apiClient.post(
        '/api/staff/contract-addendums/$addendumId/accept',
      );
      if (response.data != null && response.data is Map<String, dynamic>) {
        return StaffContractAddendumModel.fromJson(
          response.data as Map<String, dynamic>,
        );
      }
      throw 'No response received from server.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to accept contract addendum');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Staff từ chối phụ lục hợp đồng
  Future<StaffContractAddendumModel> rejectAddendum(
    int addendumId,
    String reason,
  ) async {
    try {
      final response = await _apiClient.post(
        '/api/staff/contract-addendums/$addendumId/reject',
        data: {'reason': reason},
      );
      if (response.data != null && response.data is Map<String, dynamic>) {
        return StaffContractAddendumModel.fromJson(
          response.data as Map<String, dynamic>,
        );
      }
      throw 'No response received from server.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to reject contract addendum');
    } catch (e) {
      throw e.toString();
    }
  }

  /// Tải bytes PDF phụ lục hợp đồng
  Future<Uint8List> getAddendumPdfBytes(
    int addendumId, {
    bool isDownload = false,
  }) async {
    try {
      final endpoint = isDownload
          ? '/api/staff/contract-addendums/$addendumId/pdf/download'
          : '/api/staff/contract-addendums/$addendumId/pdf';
      final response = await _apiClient.dio.get<List<int>>(
        endpoint,
        options: Options(responseType: ResponseType.bytes),
      );
      if (response.data != null) {
        return Uint8List.fromList(response.data!);
      }
      throw 'Failed to read addendum PDF.';
    } on DioException catch (e) {
      throw _extractErrorMessage(e, 'Failed to load addendum PDF');
    } catch (e) {
      throw e.toString();
    }
  }

  String _extractErrorMessage(DioException e, String defaultMessage) {
    if (e.response?.data != null && e.response!.data is Map<String, dynamic>) {
      final data = e.response!.data as Map<String, dynamic>;
      if (data['message'] != null && data['message'].toString().isNotEmpty) {
        return data['message'].toString();
      }
      if (data['title'] != null && data['title'].toString().isNotEmpty) {
        return data['title'].toString();
      }
    }
    return e.message ?? defaultMessage;
  }
}
