import 'package:flutter/material.dart';
import '../../models/payroll/payroll_preview_model.dart';
import '../../theme/app_colors.dart';
import '../../utils/format_utils.dart';

/// Shared Earnings / Compensation / Carry Forward detail sections and summary helpers
/// used across both Payroll Preview and Official Payslip without duplicating logic.
class PayrollDetailSections {
  static Widget buildBreakdownCard({
    required String title,
    required IconData titleIcon,
    required Color accentColor,
    required double totalWorkHours,
    required double fallbackHourlyRate,
    required double workPay,
    required double totalReward,
    required double grossSalary,
    required double totalCompensation,
    required double? compensationApplied,
    required double attendanceDeduction,
    required double carryForwardDeduction,
    required double deferredDeductionAmount,
    required double totalDeduction,
    required double netSalary,
    double? weeklyDeductionCap,
    List<PayrollCalculationDetailItem> details = const [],
  }) {
    final workRates = details
        .where((d) => d.isWork && d.rate != null)
        .map((d) => d.rate!)
        .toSet()
        .toList()
      ..sort();
    final rateLabel = workRates.length > 1
        ? 'multi-rate: ${workRates.map(formatCurrency).join(' → ')}'
        : formatCurrency(workRates.length == 1 ? workRates.first : fallbackHourlyRate);

    return Container(
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(titleIcon, size: 18, color: accentColor),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  title,
                  style: const TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.bold,
                    color: AppColors.textPrimary,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 16),
          buildSummaryRow(
            'Base Work Pay (${formatWorkHours(totalWorkHours)} hrs @ $rateLabel)',
            formatCurrency(workPay),
          ),
          if (totalReward > 0)
            buildSummaryRow(
              'Bonus / Reward',
              '+${formatCurrency(totalReward)}',
              valueColor: AppColors.success,
              prefixIcon: Icons.add_circle_outline_rounded,
            ),
          buildSummaryRow(
            'Gross Earnings',
            formatCurrency(grossSalary),
            isBold: true,
          ),
          const Divider(height: 20, color: AppColors.borderLight),
          if (weeklyDeductionCap != null)
            buildSummaryRow(
              'Weekly Deduction Cap (30% WorkPay)',
              formatCurrency(weeklyDeductionCap),
              valueColor: AppColors.textSecondary,
            ),
          if (totalCompensation > 0) ...[
            // Never prefix total Compensation with '-' when only AppliedAmount is deducted this period.
            buildSummaryRow(
              'Compensation (Total Incurred)',
              formatCurrency(totalCompensation),
              valueColor: AppColors.textPrimary,
            ),
            if (compensationApplied != null)
              buildSummaryRow(
                'Compensation Deducted This Period',
                '-${formatCurrency(compensationApplied)}',
                valueColor: AppColors.error,
                prefixIcon: Icons.remove_circle_outline_rounded,
              ),
          ],
          if (carryForwardDeduction > 0)
            buildSummaryRow(
              'Prior Carry Forward Applied',
              '-${formatCurrency(carryForwardDeduction)}',
              valueColor: AppColors.error,
              prefixIcon: Icons.remove_circle_outline_rounded,
            ),
          if (attendanceDeduction > 0)
            buildSummaryRow(
              'Legacy Attendance Deductions',
              '-${formatCurrency(attendanceDeduction)}',
              valueColor: AppColors.error,
              prefixIcon: Icons.remove_circle_outline_rounded,
            ),
          if (deferredDeductionAmount > 0)
            buildSummaryRow(
              'Deferred to Future Period (Not Deducted)',
              formatCurrency(deferredDeductionAmount),
              valueColor: AppColors.warning,
              prefixIcon: Icons.schedule_rounded,
            ),
          buildSummaryRow(
            'Total Applied (This Period)',
            totalDeduction > 0
                ? '-${formatCurrency(totalDeduction)}'
                : formatCurrency(0),
            valueColor: totalDeduction > 0 ? AppColors.error : AppColors.textPrimary,
            isBold: true,
          ),
          const Divider(height: 20, color: AppColors.border),
          buildSummaryRow(
            'Net Salary',
            formatCurrency(netSalary),
            valueColor: accentColor,
            isBold: true,
            isLarge: true,
          ),
        ],
      ),
    );
  }

  static Widget buildSummaryRow(
    String label,
    String value, {
    Color? valueColor,
    IconData? prefixIcon,
    bool isBold = false,
    bool isLarge = false,
  }) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (prefixIcon != null) ...[
            Padding(
              padding: const EdgeInsets.only(top: 2, right: 6),
              child: Icon(
                prefixIcon,
                size: 14,
                color: valueColor ?? AppColors.textSecondary,
              ),
            ),
          ],
          Expanded(
            child: Text(
              label,
              style: TextStyle(
                fontSize: isLarge ? 15 : 13,
                fontWeight: isBold ? FontWeight.bold : FontWeight.w500,
                color: isBold ? AppColors.textPrimary : AppColors.textSecondary,
              ),
            ),
          ),
          const SizedBox(width: 8),
          Text(
            value,
            style: TextStyle(
              fontSize: isLarge ? 17 : 13,
              fontWeight: isBold ? FontWeight.bold : FontWeight.w600,
              color: valueColor ?? AppColors.textPrimary,
            ),
          ),
        ],
      ),
    );
  }

  /// Itemized Work Pay details (hours, rate, holiday multiplier if any)
  static Widget buildWorkPayItemsSection(
    List<PayrollCalculationDetailItem> workLines, {
    Color accentColor = AppColors.primary,
  }) {
    if (workLines.isEmpty) return const SizedBox.shrink();
    return _SectionCard(
      icon: Icons.work_history_outlined,
      accentColor: accentColor,
      title: 'WorkPay Calculation Lines (${workLines.length})',
      child: Column(
        children: workLines.map((d) {
          final hasHolidayMultiplier = d.multiplier > 1.0;
          return _LineTile(
            title: d.description.isNotEmpty ? d.description : 'Work Shift',
            subtitleParts: [
              if (d.quantity != null || d.rate != null)
                '${d.quantity != null ? '${formatWorkHours(d.quantity!)} hrs' : ''}'
                    '${d.quantity != null && d.rate != null ? ' @ ' : ''}'
                    '${d.rate != null ? formatCurrency(d.rate!) : ''}',
              if (hasHolidayMultiplier)
                'Holiday Pay Multiplier: ${d.multiplier.toStringAsFixed(d.multiplier.truncateToDouble() == d.multiplier ? 1 : 2)}x',
              if (d.note != null && d.note!.isNotEmpty) d.note!,
            ],
            badgeText: hasHolidayMultiplier ? '${d.multiplier.toStringAsFixed(1)}x HOLIDAY' : 'EARNING',
            badgeColor: hasHolidayMultiplier ? const Color(0xFF0891B2) : accentColor,
            trailingValue: '+${formatCurrency(d.amount)}',
            trailingColor: AppColors.textPrimary,
          );
        }).toList(),
      ),
    );
  }

  /// Itemized Rewards Section
  static Widget buildRewardSection(
    List<PayrollCalculationDetailItem> rewards,
    double totalReward,
  ) {
    if (rewards.isEmpty) return const SizedBox.shrink();
    return _SectionCard(
      icon: Icons.workspace_premium_outlined,
      accentColor: AppColors.success,
      title: 'Rewards (${rewards.length})',
      trailingBadge: '+${formatCurrency(totalReward)}',
      child: Column(
        children: rewards.map((r) {
          return _LineTile(
            title: r.description.isNotEmpty ? r.description : 'Employee Reward',
            subtitleParts: [
              if (r.rewardCompensationId != null) 'Ref #${r.rewardCompensationId}',
              if (r.note != null && r.note!.isNotEmpty) 'Reason: ${r.note!}',
            ],
            badgeText: '+ EARNING',
            badgeColor: AppColors.success,
            trailingValue: '+${formatCurrency(r.amount)}',
            trailingColor: AppColors.success,
          );
        }).toList(),
      ),
    );
  }

  /// Itemized Compensation Section (`PENALTY` lines) — distinguishes Amount, Deducted, Deferred
  static Widget buildCompensationSection(
    List<PayrollCalculationDetailItem> compensations,
  ) {
    if (compensations.isEmpty) return const SizedBox.shrink();
    return _SectionCard(
      icon: Icons.gavel_rounded,
      accentColor: AppColors.error,
      title: 'Compensation (${compensations.length})',
      child: Column(
        children: compensations.map((c) {
          final deferred = c.compensationDeferredAmount;
          return Container(
            padding: const EdgeInsets.symmetric(vertical: 10),
            decoration: const BoxDecoration(
              border: Border(bottom: BorderSide(color: AppColors.borderLight)),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'Compensation: ${c.description.isNotEmpty ? c.description : 'Damage Compensation'}',
                            style: const TextStyle(
                              fontSize: 13.5,
                              fontWeight: FontWeight.w700,
                              color: AppColors.textPrimary,
                            ),
                          ),
                          if (c.rewardCompensationId != null)
                            Padding(
                              padding: const EdgeInsets.only(top: 2),
                              child: Text(
                                'Source #${c.rewardCompensationId}',
                                style: const TextStyle(
                                  fontSize: 11.5,
                                  color: AppColors.textMuted,
                                ),
                              ),
                            ),
                          if (c.note != null && c.note!.isNotEmpty)
                            Padding(
                              padding: const EdgeInsets.only(top: 2),
                              child: Text(
                                'Reason: ${c.note!}',
                                style: const TextStyle(
                                  fontSize: 12,
                                  color: AppColors.textSecondary,
                                ),
                              ),
                            ),
                        ],
                      ),
                    ),
                    const SizedBox(width: 8),
                    _PillBadge(label: 'COMPENSATION', color: AppColors.error),
                  ],
                ),
                const SizedBox(height: 8),
                Container(
                  padding: const EdgeInsets.all(10),
                  decoration: BoxDecoration(
                    color: AppColors.background,
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(color: AppColors.borderLight),
                  ),
                  child: Column(
                    children: [
                      _MiniMetricRow(
                        label: 'Amount',
                        value: formatCurrency(c.amount),
                        valueColor: AppColors.textPrimary,
                      ),
                      const SizedBox(height: 4),
                      _MiniMetricRow(
                        label: 'Deducted This Period',
                        value: c.appliedAmount != null
                            ? '-${formatCurrency(c.appliedAmount!)}'
                            : 'Not available',
                        valueColor: (c.appliedAmount ?? 0) > 0
                            ? AppColors.error
                            : AppColors.textSecondary,
                        isBold: true,
                      ),
                      if (deferred != null && deferred > 0) ...[
                        const SizedBox(height: 4),
                        _MiniMetricRow(
                          label: 'Deferred to Next Period',
                          value: formatCurrency(deferred),
                          valueColor: AppColors.warning,
                        ),
                      ],
                    ],
                  ),
                ),
              ],
            ),
          );
        }).toList(),
      ),
    );
  }

  /// Itemized Carry Forward Section (`CARRY_FORWARD_DEDUCTION` lines) — distinguishes Opening, Applied, Remaining
  static Widget buildCarryForwardSection(
    List<PayrollCalculationDetailItem> carryForwards,
  ) {
    if (carryForwards.isEmpty) return const SizedBox.shrink();
    return _SectionCard(
      icon: Icons.history_toggle_off_rounded,
      accentColor: const Color(0xFFB45309),
      title: 'Carry Forward Debt (${carryForwards.length})',
      child: Column(
        children: carryForwards.map((cf) {
          final remainingAfter = cf.carryForwardRemainingAfter;
          return Container(
            padding: const EdgeInsets.symmetric(vertical: 10),
            decoration: const BoxDecoration(
              border: Border(bottom: BorderSide(color: AppColors.borderLight)),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            cf.description.isNotEmpty
                                ? cf.description
                                : 'Prior Period Compensation Debt',
                            style: const TextStyle(
                              fontSize: 13.5,
                              fontWeight: FontWeight.w700,
                              color: AppColors.textPrimary,
                            ),
                          ),
                          if (cf.carryForwardId != null)
                            Padding(
                              padding: const EdgeInsets.only(top: 2),
                              child: Text(
                                'Carry Forward Ref #${cf.carryForwardId}',
                                style: const TextStyle(
                                  fontSize: 11.5,
                                  color: AppColors.textMuted,
                                ),
                              ),
                            ),
                        ],
                      ),
                    ),
                    const SizedBox(width: 8),
                    const _PillBadge(
                      label: 'PRIOR DEBT',
                      color: Color(0xFFB45309),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Container(
                  padding: const EdgeInsets.all(10),
                  decoration: BoxDecoration(
                    color: AppColors.background,
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(color: AppColors.borderLight),
                  ),
                  child: Column(
                    children: [
                      _MiniMetricRow(
                        label: 'Opening Debt Balance',
                        value: formatCurrency(cf.amount),
                        valueColor: AppColors.textPrimary,
                      ),
                      const SizedBox(height: 4),
                      _MiniMetricRow(
                        label: 'Applied This Period',
                        value: cf.appliedAmount != null
                            ? '-${formatCurrency(cf.appliedAmount!)}'
                            : 'Not available',
                        valueColor: (cf.appliedAmount ?? 0) > 0
                            ? AppColors.error
                            : AppColors.textSecondary,
                        isBold: true,
                      ),
                      if (remainingAfter != null) ...[
                        const SizedBox(height: 4),
                        _MiniMetricRow(
                          label: 'Remaining Debt After Period',
                          value: formatCurrency(remainingAfter),
                          valueColor: remainingAfter > 0
                              ? AppColors.warning
                              : AppColors.success,
                        ),
                      ],
                    ],
                  ),
                ),
              ],
            ),
          );
        }).toList(),
      ),
    );
  }

  /// Legacy historical `ATTENDANCE_DEDUCTION` lines (only shown when already present in historical data)
  static Widget buildLegacyAttendanceSection(
    List<PayrollCalculationDetailItem> legacyLines,
  ) {
    if (legacyLines.isEmpty) return const SizedBox.shrink();
    return _SectionCard(
      icon: Icons.access_time_rounded,
      accentColor: AppColors.textSecondary,
      title: 'Legacy Attendance Deductions (${legacyLines.length})',
      child: Column(
        children: legacyLines.map((l) {
          return _LineTile(
            title: l.description.isNotEmpty ? l.description : 'Attendance Deduction',
            subtitleParts: [
              if (l.note != null && l.note!.isNotEmpty) l.note!,
              'Historical snapshot record',
            ],
            badgeText: '- DEDUCTION',
            badgeColor: AppColors.error,
            trailingValue:
                '-${formatCurrency(l.appliedAmount ?? l.amount)}',
            trailingColor: AppColors.error,
          );
        }).toList(),
      ),
    );
  }
}

class _SectionCard extends StatelessWidget {
  final IconData icon;
  final Color accentColor;
  final String title;
  final String? trailingBadge;
  final Widget child;

  const _SectionCard({
    required this.icon,
    required this.accentColor,
    required this.title,
    this.trailingBadge,
    required this.child,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.surface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(icon, size: 18, color: accentColor),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  title,
                  style: const TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.bold,
                    color: AppColors.textPrimary,
                  ),
                ),
              ),
              if (trailingBadge != null)
                Text(
                  trailingBadge!,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.bold,
                    color: accentColor,
                  ),
                ),
            ],
          ),
          const SizedBox(height: 8),
          const Divider(height: 1, color: AppColors.borderLight),
          child,
        ],
      ),
    );
  }
}

class _LineTile extends StatelessWidget {
  final String title;
  final List<String> subtitleParts;
  final String badgeText;
  final Color badgeColor;
  final String trailingValue;
  final Color trailingColor;

  const _LineTile({
    required this.title,
    required this.subtitleParts,
    required this.badgeText,
    required this.badgeColor,
    required this.trailingValue,
    required this.trailingColor,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(vertical: 10),
      decoration: const BoxDecoration(
        border: Border(bottom: BorderSide(color: AppColors.borderLight)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  title,
                  style: const TextStyle(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                    color: AppColors.textPrimary,
                  ),
                ),
                for (final part in subtitleParts)
                  Padding(
                    padding: const EdgeInsets.only(top: 2),
                    child: Text(
                      part,
                      style: const TextStyle(
                        fontSize: 11.5,
                        color: AppColors.textSecondary,
                      ),
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(width: 10),
          Column(
            crossAxisAlignment: CrossAxisAlignment.end,
            children: [
              Text(
                trailingValue,
                style: TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.bold,
                  color: trailingColor,
                ),
              ),
              const SizedBox(height: 3),
              _PillBadge(label: badgeText, color: badgeColor),
            ],
          ),
        ],
      ),
    );
  }
}

class _MiniMetricRow extends StatelessWidget {
  final String label;
  final String value;
  final Color valueColor;
  final bool isBold;

  const _MiniMetricRow({
    required this.label,
    required this.value,
    required this.valueColor,
    this.isBold = false,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: Text(
            label,
            style: const TextStyle(
              fontSize: 12,
              color: AppColors.textSecondary,
            ),
          ),
        ),
        const SizedBox(width: 8),
        Text(
          value,
          style: TextStyle(
            fontSize: 12.5,
            fontWeight: isBold ? FontWeight.w700 : FontWeight.w600,
            color: valueColor,
          ),
        ),
      ],
    );
  }
}

class _PillBadge extends StatelessWidget {
  final String label;
  final Color color;

  const _PillBadge({required this.label, required this.color});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      decoration: BoxDecoration(
        color: color.withValues(alpha: 0.1),
        borderRadius: BorderRadius.circular(6),
      ),
      child: Text(
        label,
        style: TextStyle(
          fontSize: 10,
          fontWeight: FontWeight.w700,
          color: color,
        ),
      ),
    );
  }
}
