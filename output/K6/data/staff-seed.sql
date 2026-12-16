INSERT INTO working_time_rules (working_time_rule_id, rule_name, max_daily_minutes, max_weekly_minutes, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Work Rule', 480, 2400, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('working_time_rules', 'working_time_rule_id'), 10, true);

INSERT INTO attendance_rules (attendance_rule_id, rule_name, check_in_before_minutes, check_in_grace_minutes, check_out_grace_minutes, check_out_after_minutes, max_attendance_distance_meters, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Attendance Rule', 30, 15, 15, 30, 20, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendance_rules', 'attendance_rule_id'), 10, true);

UPDATE branches SET latitude = 10.7769, longitude = 106.7009 WHERE branch_id = 1;

INSERT INTO shift_templates (shift_template_id, shift_name, start_time, end_time, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Morning 6-10', '06:00:00', '10:00:00', 'ACTIVE', now(), now()),
(2, 'Afternoon 13-17', '13:00:00', '17:00:00', 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_templates', 'shift_template_id'), 10, true);

INSERT INTO product_categories (category_id, category_name, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Beverages', 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('product_categories', 'category_id'), 10, true);

INSERT INTO products (product_id, category_id, branch_id, product_code, product_name, price, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 'PROD-01', 'Espresso', 25000, 'ACTIVE', now(), now()),
(2, 1, 1, 'PROD-02', 'Inactive Tea', 20000, 'INACTIVE', now(), now()),
(3, 1, 2, 'PROD-B1', 'Branch B Latte', 30000, 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('products', 'product_id'), 10, true);

INSERT INTO employment_contracts (contract_id, contract_number, user_id, branch_id, region_id, hourly_rate, max_daily_working_minutes, max_weekly_working_minutes, start_date, employee_position_snapshot, employee_full_name_snapshot, employee_phone_snapshot, employee_address_snapshot, employee_identity_no_snapshot, branch_name_snapshot, branch_address_snapshot, region_name_snapshot, status, approved_at, staff_accepted_at, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'CTR-QA-001', '40000000-0000-0000-0000-000000000004', 1, 1, 30000, 480, 2400, '2026-01-01', 'STAFF', 'QA Staff A', '0900000004', 'QA Addr', '001095000004', 'QA Branch A', '123 QA Street A', 'Region 1', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000002', now(), now()),
(2, 'CTR-QA-002', '40000000-0000-0000-0000-000000000005', 2, 2, 25000, 480, 2400, '2026-01-01', 'STAFF', 'QA Staff B', '0900000005', 'QA Addr', '001096000005', 'QA Branch B', '456 QA Street B', 'Region 2', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000003', now(), now()),
(3, 'CTR-QA-003', '40000000-0000-0000-0000-000000000008', 1, 1, 25000, 480, 2400, '2026-12-07', 'STAFF', 'QA Payroll Staff A', '0900000008', 'QA Addr', '001097000008', 'QA Branch A', '123 QA Street A', 'Region 1', 'PENDING_STAFF', now(), NULL, '40000000-0000-0000-0000-000000000002', now(), now()),
(4, 'CTR-QA-004', '40000000-0000-0000-0000-000000000008', 1, 1, 25000, 480, 2400, '2027-01-01', 'STAFF', 'QA Payroll Staff A', '0900000008', 'QA Addr', '001097000008', 'QA Branch A', '123 QA Street A', 'Region 1', 'DRAFT', NULL, NULL, '40000000-0000-0000-0000-000000000002', now(), now()),
(5, 'CTR-QA-005', '40000000-0000-0000-0000-000000000009', 2, 2, 25000, 480, 2400, '2026-12-10', 'STAFF', 'QA Payroll Staff B', '0900000009', 'QA Addr', '001098000009', 'QA Branch B', '456 QA Street B', 'Region 2', 'PENDING_STAFF', now(), NULL, '40000000-0000-0000-0000-000000000003', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('employment_contracts', 'contract_id'), 10, true);

INSERT INTO staff_salary_history (salary_history_id, user_id, contract_id, hourly_rate, change_type, effective_from, status, created_by, created_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 30000, 'INITIAL', '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('staff_salary_history', 'salary_history_id'), 10, true);

INSERT INTO request_limit_rules (request_limit_rule_id, branch_id, request_type, max_requests_per_month, minimum_advance_days, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 'LEAVE', 5, 1, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now(), now()),
(2, 1, 'LATE_ARRIVAL', 5, 1, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now(), now()),
(3, 1, 'EARLY_LEAVE', 5, 1, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now(), now()),
(4, 1, 'SALARY_INCREASE', 2, 0, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('request_limit_rules', 'request_limit_rule_id'), 10, true);

INSERT INTO work_schedule_weeks (schedule_week_id, branch_id, week_start_date, week_end_date, registration_deadline, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, '2026-12-07', '2026-12-13', '2026-12-12T23:59:59Z', 'OPEN_REGISTRATION', '40000000-0000-0000-0000-000000000002', now(), now()),
(2, 1, '2026-12-14', '2026-12-20', '2026-12-13T23:59:59Z', 'OPEN_REGISTRATION', '40000000-0000-0000-0000-000000000002', now(), now()),
(3, 1, '2026-11-30', '2026-12-06', '2026-11-28T23:59:59Z', 'COMPLETED', '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_schedule_weeks', 'schedule_week_id'), 10, true);

INSERT INTO work_shifts (shift_id, schedule_week_id, shift_template_id, shift_name_snapshot, scheduled_start_at, scheduled_end_at, required_employees, created_by, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 'Morning 6-10', '2026-12-10T01:00:00Z', '2026-12-10T05:00:00Z', 2, '40000000-0000-0000-0000-000000000002', 'SCHEDULED', now(), now()),
(2, 1, 2, 'Afternoon 13-17', '2026-12-11T06:00:00Z', '2026-12-11T10:00:00Z', 2, '40000000-0000-0000-0000-000000000002', 'SCHEDULED', now(), now()),
(3, 2, 1, 'Next Week Shift', '2026-12-15T01:00:00Z', '2026-12-15T05:00:00Z', 2, '40000000-0000-0000-0000-000000000002', 'SCHEDULED', now(), now()),
(4, 3, 1, 'Past Week Shift', '2026-12-01T01:00:00Z', '2026-12-01T05:00:00Z', 1, '40000000-0000-0000-0000-000000000002', 'COMPLETED', now(), now()),
(5, 2, 1, 'Next Week Shift 2', '2026-12-16T01:00:00Z', '2026-12-16T05:00:00Z', 2, '40000000-0000-0000-0000-000000000002', 'SCHEDULED', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_shifts', 'shift_id'), 10, true);

INSERT INTO shift_employee_requirements (shift_requirement_id, shift_id, employee_type_id, required_count, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 2, now(), now()),
(2, 2, 1, 2, now(), now()),
(3, 3, 1, 2, now(), now()),
(4, 4, 1, 1, now(), now()),
(5, 5, 1, 2, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_employee_requirements', 'shift_requirement_id'), 10, true);

INSERT INTO shift_assignments (assignment_id, shift_id, user_id, assignment_source, assigned_by, assigned_at, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 2, '40000000-0000-0000-0000-000000000004', 'MANAGER', '40000000-0000-0000-0000-000000000002', now(), 'ASSIGNED', now(), now()),
(2, 4, '40000000-0000-0000-0000-000000000004', 'MANAGER', '40000000-0000-0000-0000-000000000002', now(), 'ASSIGNED', now(), now()),
(3, 3, '40000000-0000-0000-0000-000000000004', 'SELF_REGISTRATION', '40000000-0000-0000-0000-000000000004', now(), 'ASSIGNED', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_assignments', 'assignment_id'), 10, true);

INSERT INTO attendances (attendance_id, assignment_id, attendance_rule_id, rule_snapshot_json, employee_full_name_snapshot, shift_start_at_snapshot, shift_end_at_snapshot, branch_name_snapshot, actual_working_minutes, status, total_late_minutes, excused_late_minutes, chargeable_late_minutes, total_early_leave_minutes, excused_early_leave_minutes, chargeable_early_leave_minutes, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 2, 1, '{}', 'QA Staff A', '2026-12-01T01:00:00Z', '2026-12-01T05:00:00Z', 'QA Branch A', 240, 'PRESENT', 0, 0, 0, 0, 0, 0, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendances', 'attendance_id'), 10, true);

INSERT INTO payroll_periods (payroll_period_id, branch_id, branch_name_snapshot, schedule_week_id, period_code, period_name, start_date, end_date, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 'QA Branch A', 3, 'PAY-1-20261130', 'QA Nov Week 4', '2026-11-30', '2026-12-06', 'OPEN', '40000000-0000-0000-0000-000000000006', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('payroll_periods', 'payroll_period_id'), 10, true);

INSERT INTO timesheets (timesheet_id, user_id, payroll_period_id, total_assigned_shifts, completed_shift_count, absent_shift_count, total_scheduled_minutes, total_work_minutes, total_late_minutes, excused_late_minutes, chargeable_late_minutes, total_early_leave_minutes, excused_early_leave_minutes, chargeable_early_leave_minutes, status, staff_review_status, incomplete_shift_count, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 1, 1, 0, 240, 240, 0, 0, 0, 0, 0, 0, 'GENERATED', 'PENDING', 0, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('timesheets', 'timesheet_id'), 10, true);
