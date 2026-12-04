import 'package:flutter/material.dart';
import '../../theme/app_colors.dart';
import '../../utils/format_utils.dart';

double? _parseNullableDouble(dynamic value) {
  if (value == null) return null;
  if (value is num) return value.toDouble();
  return double.tryParse(value.toString().trim());
}

String formatWorkingHoursText(double hours, {required bool isWeekly}) {
  final formatted = hours % 1 == 0
      ? hours.toStringAsFixed(0)
      : hours.toStringAsFixed(2).replaceFirst(RegExp(r'\.?0+$'), '');
  return isWeekly ? '$formatted hrs/week' : '$formatted hrs/day';
}

/// Model tóm tắt hợp đồng lao động trong danh sách (GET /api/staff/contracts)
class StaffContractListItemModel {
  final int contractId;
  final String contractNumber;
  final String status;
  final DateTime startDate;
  final DateTime? endDate;
  final double hourlyRate;
  final double? maxDailyWorkingHours;
  final double? maxWeeklyWorkingHours;
  final String employeeFullName;
  final String employeePosition;
  final int branchId;
  final String branchName;
  final int regionId;
  final String regionName;
  final DateTime createdAt;
  final DateTime? sentToStaffAt;
  final DateTime? staffAcceptedAt;
  final String? approvedByManagerName;
  final DateTime? approvedAt;
  final bool hasPdf;

  StaffContractListItemModel({
    required this.contractId,
    required this.contractNumber,
    required this.status,
    required this.startDate,
    this.endDate,
    required this.hourlyRate,
    this.maxDailyWorkingHours,
    this.maxWeeklyWorkingHours,
    this.employeeFullName = '',
    required this.employeePosition,
    required this.branchId,
    required this.branchName,
    required this.regionId,
    required this.regionName,
    required this.createdAt,
    this.sentToStaffAt,
    this.staffAcceptedAt,
    this.approvedByManagerName,
    this.approvedAt,
    required this.hasPdf,
  });

  factory StaffContractListItemModel.fromJson(Map<String, dynamic> json) {
    return StaffContractListItemModel(
      contractId: json['contractId'] as int? ?? 0,
      contractNumber: json['contractNumber']?.toString() ?? '',
      status: json['status']?.toString() ?? 'DRAFT',
      startDate: json['startDate'] != null
          ? DateTime.tryParse(json['startDate'].toString()) ?? DateTime.now()
          : DateTime.now(),
      endDate: json['endDate'] != null
          ? DateTime.tryParse(json['endDate'].toString())
          : null,
      hourlyRate: (json['hourlyRate'] as num?)?.toDouble() ?? 0.0,
      maxDailyWorkingHours: _parseNullableDouble(json['maxDailyWorkingHours']),
      maxWeeklyWorkingHours: _parseNullableDouble(json['maxWeeklyWorkingHours']),
      employeeFullName:
          json['employeeFullName']?.toString() ??
          json['employeeFullNameSnapshot']?.toString() ??
          json['employeeName']?.toString() ??
          '',
      employeePosition: json['employeePosition']?.toString() ?? '',
      branchId: json['branchId'] as int? ?? 0,
      branchName: json['branchName']?.toString() ?? '',
      regionId: json['regionId'] as int? ?? 0,
      regionName: json['regionName']?.toString() ?? '',
      createdAt: json['createdAt'] != null
          ? DateTime.tryParse(json['createdAt'].toString()) ?? DateTime.now()
          : DateTime.now(),
      sentToStaffAt: json['sentToStaffAt'] != null
          ? DateTime.tryParse(json['sentToStaffAt'].toString())
          : null,
      staffAcceptedAt: json['staffAcceptedAt'] != null
          ? DateTime.tryParse(json['staffAcceptedAt'].toString())
          : null,
      approvedByManagerName: json['approvedByManagerName'] as String?,
      approvedAt: json['approvedAt'] != null
          ? DateTime.tryParse(json['approvedAt'].toString())
          : null,
      hasPdf: json['hasPdf'] as bool? ?? false,
    );
  }

  bool get isPendingStaff => status.toUpperCase() == 'PENDING_STAFF';
  bool get isActive => status.toUpperCase() == 'ACTIVE';
  bool get isScheduled => status.toUpperCase() == 'SCHEDULED';
  bool get isExpired => status.toUpperCase() == 'EXPIRED';
  bool get isCancelled => status.toUpperCase() == 'CANCELLED';
  bool get isTerminated => status.toUpperCase() == 'TERMINATED';
  bool get isPendingManagerApproval =>
      status.toUpperCase() == 'PENDING_MANAGER_APPROVAL';

  String get statusDisplayName {
    switch (status.toUpperCase()) {
      case 'PENDING_STAFF':
        return 'Pending Acceptance';
      case 'PENDING_MANAGER_APPROVAL':
        return 'Pending Manager Approval';
      case 'ACTIVE':
        return 'Active';
      case 'SCHEDULED':
        return 'Scheduled (Pending Start)';
      case 'EXPIRED':
        return 'Expired';
      case 'CANCELLED':
        return 'Cancelled';
      case 'TERMINATED':
        return 'Terminated';
      default:
        return status;
    }
  }

  Color get statusColor {
    switch (status.toUpperCase()) {
      case 'PENDING_STAFF':
        return AppColors.warning;
      case 'PENDING_MANAGER_APPROVAL':
        return const Color(0xFF4F46E5);
      case 'ACTIVE':
        return const Color(0xFF059669);
      case 'SCHEDULED':
        return AppColors.info;
      case 'EXPIRED':
        return AppColors.textMuted;
      case 'CANCELLED':
      case 'TERMINATED':
        return AppColors.error;
      default:
        return AppColors.textSecondary;
    }
  }

  String get formattedHourlyRate => '${formatCurrency(hourlyRate)}/hr';

  String get formattedMaxDailyHours => maxDailyWorkingHours != null
      ? formatWorkingHoursText(maxDailyWorkingHours!, isWeekly: false)
      : 'Not specified';

  String get formattedMaxWeeklyHours => maxWeeklyWorkingHours != null
      ? formatWorkingHoursText(maxWeeklyWorkingHours!, isWeekly: true)
      : 'Not specified';
}

/// Model chi tiết hợp đồng lao động (GET /api/staff/contracts/{id})
class StaffContractDetailModel {
  final int contractId;
  final String contractNumber;
  final String status;
  final DateTime startDate;
  final DateTime? endDate;
  final double hourlyRate;
  final double? maxDailyWorkingHours;
  final double? maxWeeklyWorkingHours;
  final String? applicableWorkingTimeRuleName;
  final double? applicableRuleMaxDailyHours;
  final double? applicableRuleMaxWeeklyHours;
  final String employeeFullName;
  final String employeePosition;
  final String? contractTerms;
  final int branchId;
  final String branchName;
  final String branchAddress;
  final int regionId;
  final String regionName;
  final double? regionalMinimumWage;
  final String? createdByManagerName;
  final DateTime createdAt;
  final DateTime? sentToStaffAt;
  final DateTime? staffAcceptedAt;
  final String? approvedByManagerName;
  final DateTime? approvedAt;
  final bool hasPdf;
  final bool canAccept;
  final String? cannotAcceptReason;
  final bool canSubmitChangeRequest;
  final String? cannotSubmitChangeRequestReason;
  final int? openChangeRequestId;
  final String? openChangeRequestStatus;
  final String? terminationReason;
  final DateTime? terminationEffectiveAt;
  final String? cancellationReason;
  final DateTime? cancelledAt;

  StaffContractDetailModel({
    required this.contractId,
    required this.contractNumber,
    required this.status,
    required this.startDate,
    this.endDate,
    required this.hourlyRate,
    this.maxDailyWorkingHours,
    this.maxWeeklyWorkingHours,
    this.applicableWorkingTimeRuleName,
    this.applicableRuleMaxDailyHours,
    this.applicableRuleMaxWeeklyHours,
    this.employeeFullName = '',
    required this.employeePosition,
    this.contractTerms,
    required this.branchId,
    required this.branchName,
    required this.branchAddress,
    required this.regionId,
    required this.regionName,
    this.regionalMinimumWage,
    this.createdByManagerName,
    required this.createdAt,
    this.sentToStaffAt,
    this.staffAcceptedAt,
    this.approvedByManagerName,
    this.approvedAt,
    required this.hasPdf,
    required this.canAccept,
    this.cannotAcceptReason,
    required this.canSubmitChangeRequest,
    this.cannotSubmitChangeRequestReason,
    this.openChangeRequestId,
    this.openChangeRequestStatus,
    this.terminationReason,
    this.terminationEffectiveAt,
    this.cancellationReason,
    this.cancelledAt,
  });

  factory StaffContractDetailModel.fromJson(Map<String, dynamic> json) {
    return StaffContractDetailModel(
      contractId: json['contractId'] as int? ?? 0,
      contractNumber: json['contractNumber']?.toString() ?? '',
      status: json['status']?.toString() ?? 'DRAFT',
      startDate: json['startDate'] != null
          ? DateTime.tryParse(json['startDate'].toString()) ?? DateTime.now()
          : DateTime.now(),
      endDate: json['endDate'] != null
          ? DateTime.tryParse(json['endDate'].toString())
          : null,
      hourlyRate: (json['hourlyRate'] as num?)?.toDouble() ?? 0.0,
      maxDailyWorkingHours: _parseNullableDouble(json['maxDailyWorkingHours']),
      maxWeeklyWorkingHours: _parseNullableDouble(json['maxWeeklyWorkingHours']),
      applicableWorkingTimeRuleName:
          json['applicableWorkingTimeRuleName']?.toString(),
      applicableRuleMaxDailyHours: _parseNullableDouble(
        json['applicableRuleMaxDailyHours'],
      ),
      applicableRuleMaxWeeklyHours: _parseNullableDouble(
        json['applicableRuleMaxWeeklyHours'],
      ),
      employeeFullName:
          json['employeeFullName']?.toString() ??
          json['employeeFullNameSnapshot']?.toString() ??
          json['employeeName']?.toString() ??
          '',
      employeePosition: json['employeePosition']?.toString() ?? '',
      contractTerms: json['contractTerms'] as String?,
      branchId: json['branchId'] as int? ?? 0,
      branchName: json['branchName']?.toString() ?? '',
      branchAddress: json['branchAddress']?.toString() ?? '',
      regionId: json['regionId'] as int? ?? 0,
      regionName: json['regionName']?.toString() ?? '',
      regionalMinimumWage: (json['regionalMinimumWage'] as num?)?.toDouble(),
      createdByManagerName: json['createdByManagerName'] as String?,
      createdAt: json['createdAt'] != null
          ? DateTime.tryParse(json['createdAt'].toString()) ?? DateTime.now()
          : DateTime.now(),
      sentToStaffAt: json['sentToStaffAt'] != null
          ? DateTime.tryParse(json['sentToStaffAt'].toString())
          : null,
      staffAcceptedAt: json['staffAcceptedAt'] != null
          ? DateTime.tryParse(json['staffAcceptedAt'].toString())
          : null,
      approvedByManagerName: json['approvedByManagerName'] as String?,
      approvedAt: json['approvedAt'] != null
          ? DateTime.tryParse(json['approvedAt'].toString())
          : null,
      hasPdf: json['hasPdf'] as bool? ?? false,
      canAccept: json['canAccept'] as bool? ?? false,
      cannotAcceptReason: json['cannotAcceptReason'] as String?,
      canSubmitChangeRequest: json['canSubmitChangeRequest'] as bool? ?? false,
      cannotSubmitChangeRequestReason:
          json['cannotSubmitChangeRequestReason'] as String?,
      openChangeRequestId: json['openChangeRequestId'] as int?,
      openChangeRequestStatus: json['openChangeRequestStatus'] as String?,
      terminationReason: json['terminationReason'] as String?,
      terminationEffectiveAt: json['terminationEffectiveAt'] != null
          ? DateTime.tryParse(json['terminationEffectiveAt'].toString())
          : null,
      cancellationReason: json['cancellationReason'] as String?,
      cancelledAt: json['cancelledAt'] != null
          ? DateTime.tryParse(json['cancelledAt'].toString())
          : null,
    );
  }

  bool get isPendingStaff => status.toUpperCase() == 'PENDING_STAFF';
  bool get isActive => status.toUpperCase() == 'ACTIVE';
  bool get isScheduled => status.toUpperCase() == 'SCHEDULED';
  bool get isExpired => status.toUpperCase() == 'EXPIRED';
  bool get isCancelled => status.toUpperCase() == 'CANCELLED';
  bool get isTerminated => status.toUpperCase() == 'TERMINATED';
  bool get isPendingManagerApproval =>
      status.toUpperCase() == 'PENDING_MANAGER_APPROVAL';

  String get statusDisplayName {
    switch (status.toUpperCase()) {
      case 'PENDING_STAFF':
        return 'Pending Acceptance';
      case 'PENDING_MANAGER_APPROVAL':
        return 'Pending Manager Approval';
      case 'ACTIVE':
        return 'Active';
      case 'SCHEDULED':
        return 'Scheduled (Pending Start)';
      case 'EXPIRED':
        return 'Expired';
      case 'CANCELLED':
        return 'Cancelled';
      case 'TERMINATED':
        return 'Terminated';
      default:
        return status;
    }
  }

  String get formattedHourlyRate => '${formatCurrency(hourlyRate)}/hr';

  String get formattedMaxDailyHours => maxDailyWorkingHours != null
      ? formatWorkingHoursText(maxDailyWorkingHours!, isWeekly: false)
      : 'Not specified';

  String get formattedMaxWeeklyHours => maxWeeklyWorkingHours != null
      ? formatWorkingHoursText(maxWeeklyWorkingHours!, isWeekly: true)
      : 'Not specified';
}

/// Model chi tiết từng trường yêu cầu thay đổi
class ContractChangeRequestItemDetailModel {
  final int changeRequestItemId;
  final String fieldName;
  final String? originalValue;
  final String proposedValue;
  final String? reason;

  ContractChangeRequestItemDetailModel({
    required this.changeRequestItemId,
    required this.fieldName,
    this.originalValue,
    required this.proposedValue,
    this.reason,
  });

  factory ContractChangeRequestItemDetailModel.fromJson(
    Map<String, dynamic> json,
  ) {
    return ContractChangeRequestItemDetailModel(
      changeRequestItemId: json['changeRequestItemId'] as int? ?? 0,
      fieldName: json['fieldName']?.toString() ?? '',
      originalValue: json['originalValue']?.toString(),
      proposedValue: json['proposedValue']?.toString() ?? '',
      reason: json['reason'] as String?,
    );
  }

  String get fieldDisplayName {
    switch (fieldName.trim().toLowerCase()) {
      case 'startdate':
        return 'Contract Start Date';
      case 'enddate':
        return 'Contract End Date';
      case 'employeeposition':
      case 'position':
        return 'Position / Title';
      case 'hourlyrate':
        return 'Base Hourly Rate';
      case 'maxdailyworkinghours':
        return 'Maximum Daily Working Hours';
      case 'maxweeklyworkinghours':
        return 'Maximum Weekly Working Hours';
      case 'contractterms':
      case 'terms':
        return 'Contract Terms';
      case 'other':
        return 'Other Details';
      default:
        return fieldName;
    }
  }
}

/// Model yêu cầu thay đổi hợp đồng (GET /api/staff/contracts/{id}/change-requests)
class StaffContractChangeRequestModel {
  final int changeRequestId;
  final int contractId;
  final String requestType;
  final String? staffComment;
  final String status;
  final DateTime? submittedAt;
  final String? reviewComment;
  final DateTime? reviewedAt;
  final DateTime createdAt;
  final List<ContractChangeRequestItemDetailModel> items;
  final String? contractNumber;
  final String? employeePosition;
  final String? branchName;

  StaffContractChangeRequestModel({
    required this.changeRequestId,
    required this.contractId,
    required this.requestType,
    this.staffComment,
    required this.status,
    this.submittedAt,
    this.reviewComment,
    this.reviewedAt,
    required this.createdAt,
    required this.items,
    this.contractNumber,
    this.employeePosition,
    this.branchName,
  });

  factory StaffContractChangeRequestModel.fromJson(Map<String, dynamic> json) {
    final list = json['items'] as List? ?? [];
    return StaffContractChangeRequestModel(
      changeRequestId: json['changeRequestId'] as int? ?? 0,
      contractId: json['contractId'] as int? ?? 0,
      requestType: json['requestType']?.toString() ?? 'CHANGE_REQUEST',
      staffComment: json['staffComment'] as String?,
      status: json['status']?.toString() ?? 'SUBMITTED',
      submittedAt: json['submittedAt'] != null
          ? DateTime.tryParse(json['submittedAt'].toString())
          : null,
      reviewComment: json['reviewComment'] as String?,
      reviewedAt: json['reviewedAt'] != null
          ? DateTime.tryParse(json['reviewedAt'].toString())
          : null,
      createdAt: json['createdAt'] != null
          ? DateTime.tryParse(json['createdAt'].toString()) ?? DateTime.now()
          : DateTime.now(),
      items: list
          .map(
            (e) => ContractChangeRequestItemDetailModel.fromJson(
              e as Map<String, dynamic>,
            ),
          )
          .toList(),
      contractNumber: json['contractNumber'] as String?,
      employeePosition: json['employeePosition'] as String?,
      branchName: json['branchName'] as String?,
    );
  }

  StaffContractChangeRequestModel copyWith({
    int? changeRequestId,
    int? contractId,
    String? requestType,
    String? staffComment,
    String? status,
    DateTime? submittedAt,
    String? reviewComment,
    DateTime? reviewedAt,
    DateTime? createdAt,
    List<ContractChangeRequestItemDetailModel>? items,
    String? contractNumber,
    String? employeePosition,
    String? branchName,
  }) {
    return StaffContractChangeRequestModel(
      changeRequestId: changeRequestId ?? this.changeRequestId,
      contractId: contractId ?? this.contractId,
      requestType: requestType ?? this.requestType,
      staffComment: staffComment ?? this.staffComment,
      status: status ?? this.status,
      submittedAt: submittedAt ?? this.submittedAt,
      reviewComment: reviewComment ?? this.reviewComment,
      reviewedAt: reviewedAt ?? this.reviewedAt,
      createdAt: createdAt ?? this.createdAt,
      items: items ?? this.items,
      contractNumber: contractNumber ?? this.contractNumber,
      employeePosition: employeePosition ?? this.employeePosition,
      branchName: branchName ?? this.branchName,
    );
  }

  bool get isSubmitted =>
      status.toUpperCase() == 'SUBMITTED' ||
      status.toUpperCase() == 'PENDING' ||
      status.toUpperCase() == 'PENDING_APPROVAL';
  bool get isApproved => status.toUpperCase() == 'APPROVED';
  bool get isRejected => status.toUpperCase() == 'REJECTED';

  String get statusDisplayName {
    switch (status.toUpperCase()) {
      case 'SUBMITTED':
      case 'PENDING':
      case 'PENDING_APPROVAL':
        return 'Pending Review';
      case 'APPROVED':
        return 'Approved';
      case 'REJECTED':
        return 'Rejected';
      default:
        return status;
    }
  }
}

/// Input model khi gửi yêu cầu thay đổi hợp đồng
class ContractChangeRequestItemInputModel {
  final String fieldName;
  final String proposedValue;
  final String? reason;

  ContractChangeRequestItemInputModel({
    required this.fieldName,
    required this.proposedValue,
    this.reason,
  });

  Map<String, dynamic> toJson() {
    return {
      'fieldName': fieldName,
      'proposedValue': proposedValue,
      if (reason != null && reason!.isNotEmpty) 'reason': reason,
    };
  }
}

/// Model phụ lục hợp đồng lao động (GET /api/staff/contracts/{contractId}/addendums)
class StaffContractAddendumModel {
  final int addendumId;
  final int contractId;
  final String contractNumber;
  final String addendumNumber;
  final String addendumType;
  final int? previousAddendumId;
  final String? previousAddendumNumber;
  final int? regionalMinimumWageId;
  final String? regionalMinimumWageName;
  final double? oldHourlyRate;
  final double? newHourlyRate;
  final double? minimumHourlyRateSnapshot;
  final DateTime effectiveFrom;
  final String reason;
  final String? terms;
  final String status;
  final bool hasPdf;
  final String? templateVersion;
  final String? createdByManagerName;
  final DateTime createdAt;
  final DateTime? sentToStaffAt;
  final DateTime? staffAcceptedAt;
  final DateTime? staffRejectedAt;
  final String? staffRejectionReason;
  final String? approvedByManagerName;
  final DateTime? approvedAt;
  final DateTime? cancelledAt;
  final String? cancellationReason;
  final bool canAccept;
  final bool canReject;

  StaffContractAddendumModel({
    required this.addendumId,
    required this.contractId,
    required this.contractNumber,
    required this.addendumNumber,
    required this.addendumType,
    this.previousAddendumId,
    this.previousAddendumNumber,
    this.regionalMinimumWageId,
    this.regionalMinimumWageName,
    this.oldHourlyRate,
    this.newHourlyRate,
    this.minimumHourlyRateSnapshot,
    required this.effectiveFrom,
    required this.reason,
    this.terms,
    required this.status,
    required this.hasPdf,
    this.templateVersion,
    this.createdByManagerName,
    required this.createdAt,
    this.sentToStaffAt,
    this.staffAcceptedAt,
    this.staffRejectedAt,
    this.staffRejectionReason,
    this.approvedByManagerName,
    this.approvedAt,
    this.cancelledAt,
    this.cancellationReason,
    required this.canAccept,
    required this.canReject,
  });

  factory StaffContractAddendumModel.fromJson(Map<String, dynamic> json) {
    return StaffContractAddendumModel(
      addendumId: json['addendumId'] as int? ?? 0,
      contractId: json['contractId'] as int? ?? 0,
      contractNumber: json['contractNumber']?.toString() ?? '',
      addendumNumber: json['addendumNumber']?.toString() ?? '',
      addendumType: json['addendumType']?.toString() ?? 'OTHER',
      previousAddendumId: json['previousAddendumId'] as int?,
      previousAddendumNumber: json['previousAddendumNumber'] as String?,
      regionalMinimumWageId: json['regionalMinimumWageId'] as int?,
      regionalMinimumWageName: json['regionalMinimumWageName'] as String?,
      oldHourlyRate: (json['oldHourlyRate'] as num?)?.toDouble(),
      newHourlyRate: (json['newHourlyRate'] as num?)?.toDouble(),
      minimumHourlyRateSnapshot:
          (json['minimumHourlyRateSnapshot'] as num?)?.toDouble(),
      effectiveFrom: json['effectiveFrom'] != null
          ? DateTime.tryParse(json['effectiveFrom'].toString()) ?? DateTime.now()
          : DateTime.now(),
      reason: json['reason']?.toString() ?? '',
      terms: json['terms'] as String?,
      status: json['status']?.toString() ?? 'PENDING_STAFF',
      hasPdf: json['hasPdf'] as bool? ?? false,
      templateVersion: json['templateVersion'] as String?,
      createdByManagerName: json['createdByManagerName'] as String?,
      createdAt: json['createdAt'] != null
          ? DateTime.tryParse(json['createdAt'].toString()) ?? DateTime.now()
          : DateTime.now(),
      sentToStaffAt: json['sentToStaffAt'] != null
          ? DateTime.tryParse(json['sentToStaffAt'].toString())
          : null,
      staffAcceptedAt: json['staffAcceptedAt'] != null
          ? DateTime.tryParse(json['staffAcceptedAt'].toString())
          : null,
      staffRejectedAt: json['staffRejectedAt'] != null
          ? DateTime.tryParse(json['staffRejectedAt'].toString())
          : null,
      staffRejectionReason: json['staffRejectionReason'] as String?,
      approvedByManagerName: json['approvedByManagerName'] as String?,
      approvedAt: json['approvedAt'] != null
          ? DateTime.tryParse(json['approvedAt'].toString())
          : null,
      cancelledAt: json['cancelledAt'] != null
          ? DateTime.tryParse(json['cancelledAt'].toString())
          : null,
      cancellationReason: json['cancellationReason'] as String?,
      canAccept: json['canAccept'] as bool? ?? false,
      canReject: json['canReject'] as bool? ?? false,
    );
  }

  bool get isPendingManagerApproval =>
      status.toUpperCase() == 'PENDING_MANAGER_APPROVAL';

  String get statusDisplayName {
    switch (status.toUpperCase()) {
      case 'PENDING_STAFF':
        return 'Pending Confirmation';
      case 'PENDING_MANAGER_APPROVAL':
        return 'Waiting for Manager Approval';
      case 'ACTIVE':
        return 'Active';
      case 'SCHEDULED':
        return 'Scheduled';
      case 'REJECTED':
        return 'Rejected';
      case 'CANCELLED':
        return 'Cancelled';
      case 'SUPERSEDED':
        return 'Superseded';
      case 'EXPIRED':
        return 'Expired';
      default:
        return status;
    }
  }

  Color get statusColor {
    switch (status.toUpperCase()) {
      case 'PENDING_STAFF':
        return AppColors.warning;
      case 'PENDING_MANAGER_APPROVAL':
        return const Color(0xFF4F46E5);
      case 'ACTIVE':
        return const Color(0xFF059669);
      case 'SCHEDULED':
        return AppColors.info;
      case 'REJECTED':
      case 'CANCELLED':
        return AppColors.error;
      default:
        return AppColors.textMuted;
    }
  }
}
