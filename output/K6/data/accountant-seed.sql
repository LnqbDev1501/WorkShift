INSERT INTO working_time_rules (working_time_rule_id, rule_name, max_daily_minutes, max_weekly_minutes, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Work Rule', 480, 2400, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('working_time_rules', 'working_time_rule_id'), 10, true);

INSERT INTO attendance_rules (attendance_rule_id, rule_name, check_in_before_minutes, check_in_grace_minutes, check_out_grace_minutes, check_out_after_minutes, max_attendance_distance_meters, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Attendance Rule', 30, 15, 15, 30, 20, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendance_rules', 'attendance_rule_id'), 10, true);

INSERT INTO shift_templates (shift_template_id, shift_name, start_time, end_time, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Morning 6-10', '06:00:00', '10:00:00', 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_templates', 'shift_template_id'), 10, true);

INSERT INTO employment_contracts (contract_id, contract_number, user_id, branch_id, region_id, hourly_rate, max_daily_working_minutes, max_weekly_working_minutes, start_date, employee_position_snapshot, employee_full_name_snapshot, employee_phone_snapshot, employee_address_snapshot, employee_identity_no_snapshot, branch_name_snapshot, branch_address_snapshot, region_name_snapshot, status, approved_at, staff_accepted_at, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'CTR-QA-001', '40000000-0000-0000-0000-000000000008', 1, 1, 30000, 480, 2400, '2026-01-01', 'STAFF', 'QA Payroll Staff A', '0900000008', 'QA Addr', '001097000008', 'QA Branch A', '123 QA Street A', 'Region 1', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('employment_contracts', 'contract_id'), 10, true);

INSERT INTO staff_salary_history (salary_history_id, user_id, contract_id, hourly_rate, change_type, effective_from, status, created_by, created_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000008', 1, 30000, 'INITIAL', '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('staff_salary_history', 'salary_history_id'), 10, true);

INSERT INTO work_schedule_weeks (schedule_week_id, branch_id, week_start_date, week_end_date, registration_deadline, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, '2026-11-30', '2026-12-06', '2026-11-28T23:59:59Z', 'COMPLETED', '40000000-0000-0000-0000-000000000002', now(), now()),
(2, 1, '2026-11-23', '2026-11-29', '2026-11-21T23:59:59Z', 'COMPLETED', '40000000-0000-0000-0000-000000000002', now(), now()),
(3, 1, '2026-11-16', '2026-11-22', '2026-11-14T23:59:59Z', 'CANCELLED', '40000000-0000-0000-0000-000000000002', now(), now()),
(4, 2, '2026-11-30', '2026-12-06', '2026-11-28T23:59:59Z', 'COMPLETED', '40000000-0000-0000-0000-000000000003', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_schedule_weeks', 'schedule_week_id'), 10, true);

INSERT INTO work_shifts (shift_id, schedule_week_id, shift_template_id, shift_name_snapshot, scheduled_start_at, scheduled_end_at, required_employees, created_by, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 2, 1, 'Morning 6-10', '2026-11-24T01:00:00Z', '2026-11-24T05:00:00Z', 1, '40000000-0000-0000-0000-000000000002', 'COMPLETED', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_shifts', 'shift_id'), 10, true);

INSERT INTO shift_assignments (assignment_id, shift_id, user_id, assignment_source, assigned_by, assigned_at, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, '40000000-0000-0000-0000-000000000008', 'MANAGER', '40000000-0000-0000-0000-000000000002', now(), 'ASSIGNED', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_assignments', 'assignment_id'), 10, true);

INSERT INTO attendances (attendance_id, assignment_id, attendance_rule_id, rule_snapshot_json, employee_full_name_snapshot, shift_start_at_snapshot, shift_end_at_snapshot, branch_name_snapshot, actual_working_minutes, status, total_late_minutes, excused_late_minutes, chargeable_late_minutes, total_early_leave_minutes, excused_early_leave_minutes, chargeable_early_leave_minutes, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, '{}', 'QA Payroll Staff A', '2026-11-24T01:00:00Z', '2026-11-24T05:00:00Z', 'QA Branch A', 240, 'PRESENT', 0, 0, 0, 0, 0, 0, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendances', 'attendance_id'), 10, true);

INSERT INTO payroll_periods (payroll_period_id, branch_id, branch_name_snapshot, schedule_week_id, period_code, period_name, start_date, end_date, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 'QA Branch A', 2, 'PAY-1-20261123', 'QA Nov Week 3', '2026-11-23', '2026-11-29', 'OPEN', '40000000-0000-0000-0000-000000000006', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('payroll_periods', 'payroll_period_id'), 10, true);

INSERT INTO timesheets (timesheet_id, user_id, payroll_period_id, total_assigned_shifts, completed_shift_count, absent_shift_count, total_scheduled_minutes, total_work_minutes, total_late_minutes, excused_late_minutes, chargeable_late_minutes, total_early_leave_minutes, excused_early_leave_minutes, chargeable_early_leave_minutes, status, staff_review_status, reviewed_by, reviewed_at, incomplete_shift_count, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000008', 1, 1, 1, 0, 240, 240, 0, 0, 0, 0, 0, 0, 'REVIEWED', 'CONFIRMED', '40000000-0000-0000-0000-000000000002', now(), 0, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('timesheets', 'timesheet_id'), 10, true);
