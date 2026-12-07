INSERT INTO working_time_rules (working_time_rule_id, rule_name, max_daily_minutes, max_weekly_minutes, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Work Rule', 480, 2400, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('working_time_rules', 'working_time_rule_id'), 10, true);

INSERT INTO attendance_rules (attendance_rule_id, rule_name, check_in_before_minutes, check_in_grace_minutes, check_out_grace_minutes, check_out_after_minutes, max_attendance_distance_meters, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Attendance Rule', 30, 15, 15, 30, 15, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendance_rules', 'attendance_rule_id'), 10, true);

INSERT INTO shift_templates (shift_template_id, shift_name, start_time, end_time, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Morning 6-10', '06:00:00', '10:00:00', 'ACTIVE', now(), now()),
(2, 'Afternoon 13-17', '13:00:00', '17:00:00', 'ACTIVE', now(), now()),
(3, 'Inactive Tpl', '18:00:00', '21:00:00', 'INACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_templates', 'shift_template_id'), 10, true);

INSERT INTO product_categories (category_id, category_name, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Beverages', 'ACTIVE', now(), now()),
(2, 'Archived Cat', 'INACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('product_categories', 'category_id'), 10, true);

INSERT INTO products (product_id, category_id, branch_id, product_code, product_name, price, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 'PROD-01', 'Espresso', 20000, 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('products', 'product_id'), 10, true);

INSERT INTO employment_contracts (contract_id, contract_number, user_id, branch_id, region_id, hourly_rate, start_date, employee_position_snapshot, employee_full_name_snapshot, employee_phone_snapshot, employee_address_snapshot, employee_identity_no_snapshot, branch_name_snapshot, branch_address_snapshot, region_name_snapshot, status, approved_at, staff_accepted_at, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'CTR-QA-001', '40000000-0000-0000-0000-000000000004', 1, 1, 30000, '2026-01-01', 'STAFF', 'QA Staff A', '0900000004', 'QA Addr', '001095000004', 'QA Branch A', '123 QA Street A', 'Region 1', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000002', now(), now()),
(2, 'CTR-QA-002', '40000000-0000-0000-0000-000000000005', 2, 2, 25000, '2026-01-01', 'STAFF', 'QA Staff B', '0900000005', 'QA Addr', '001096000005', 'QA Branch B', '456 QA Street B', 'Region 2', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000003', now(), now()),
(3, 'CTR-QA-003', '40000000-0000-0000-0000-000000000008', 1, 1, 20000, '2026-01-01', 'STAFF', 'QA Payroll Staff A', '0900000008', 'QA Addr', '001097000008', 'QA Branch A', '123 QA Street A', 'Region 1', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('employment_contracts', 'contract_id'), 10, true);

INSERT INTO staff_salary_history (salary_history_id, user_id, contract_id, hourly_rate, change_type, effective_from, status, created_by, created_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 30000, 'INITIAL', '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now()),
(2, '40000000-0000-0000-0000-000000000008', 3, 20000, 'INITIAL', '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000002', now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('staff_salary_history', 'salary_history_id'), 10, true);

INSERT INTO work_schedule_weeks (schedule_week_id, branch_id, week_start_date, week_end_date, registration_deadline, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, '2026-12-07', '2026-12-13', '2026-12-06T23:59:59Z', 'OPEN_REGISTRATION', '40000000-0000-0000-0000-000000000002', now(), now()),
(2, 1, '2026-12-21', '2026-12-27', '2026-12-19T23:59:59Z', 'DRAFT', '40000000-0000-0000-0000-000000000002', now(), now()),
(3, 2, '2026-12-07', '2026-12-13', '2026-12-06T23:59:59Z', 'OPEN_REGISTRATION', '40000000-0000-0000-0000-000000000003', now(), now()),
(4, 1, '2026-11-30', '2026-12-06', '2026-11-28T23:59:59Z', 'COMPLETED', '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_schedule_weeks', 'schedule_week_id'), 10, true);

INSERT INTO work_shifts (shift_id, schedule_week_id, shift_template_id, shift_name_snapshot, scheduled_start_at, scheduled_end_at, required_employees, created_by, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 'Morning 6-10', '2026-12-07T01:00:00Z', '2026-12-07T05:00:00Z', 1, '40000000-0000-0000-0000-000000000002', 'SCHEDULED', now(), now()),
(2, 1, 2, 'Afternoon 13-17', '2026-12-10T06:00:00Z', '2026-12-10T10:00:00Z', 2, '40000000-0000-0000-0000-000000000002', 'SCHEDULED', now(), now()),
(3, 3, 1, 'Branch B Shift', '2026-12-08T01:00:00Z', '2026-12-08T05:00:00Z', 1, '40000000-0000-0000-0000-000000000003', 'SCHEDULED', now(), now()),
(4, 4, 1, 'Past Week Shift', '2026-12-01T01:00:00Z', '2026-12-01T05:00:00Z', 1, '40000000-0000-0000-0000-000000000002', 'COMPLETED', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_shifts', 'shift_id'), 10, true);

INSERT INTO shift_employee_requirements (shift_requirement_id, shift_id, employee_type_id, required_count, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 1, now(), now()),
(2, 2, 1, 2, now(), now()),
(3, 3, 1, 1, now(), now()),
(4, 4, 1, 1, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_employee_requirements', 'shift_requirement_id'), 10, true);

INSERT INTO shift_assignments (assignment_id, shift_id, user_id, assignment_source, assigned_by, assigned_at, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, '40000000-0000-0000-0000-000000000004', 'MANAGER', '40000000-0000-0000-0000-000000000002', now(), 'ASSIGNED', now(), now()),
(2, 3, '40000000-0000-0000-0000-000000000005', 'MANAGER', '40000000-0000-0000-0000-000000000003', now(), 'ASSIGNED', now(), now()),
(3, 4, '40000000-0000-0000-0000-000000000004', 'MANAGER', '40000000-0000-0000-0000-000000000002', now(), 'ASSIGNED', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('shift_assignments', 'assignment_id'), 10, true);

INSERT INTO attendances (attendance_id, assignment_id, attendance_rule_id, rule_snapshot_json, employee_full_name_snapshot, shift_start_at_snapshot, shift_end_at_snapshot, branch_name_snapshot, actual_working_minutes, status, total_late_minutes, excused_late_minutes, chargeable_late_minutes, total_early_leave_minutes, excused_early_leave_minutes, chargeable_early_leave_minutes, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, '{}', 'QA Staff A', '2026-12-07T01:00:00Z', '2026-12-07T05:00:00Z', 'QA Branch A', 240, 'PRESENT', 0, 0, 0, 0, 0, 0, now(), now()),
(2, 3, 1, '{}', 'QA Staff A', '2026-12-01T01:00:00Z', '2026-12-01T05:00:00Z', 'QA Branch A', 240, 'PRESENT', 0, 0, 0, 0, 0, 0, now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendances', 'attendance_id'), 10, true);

INSERT INTO employee_requests (request_id, user_id, branch_id, request_type, status, reason, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 'LEAVE', 'PENDING', 'Family matter', now(), now()),
(2, '40000000-0000-0000-0000-000000000005', 2, 'LEAVE', 'PENDING', 'Branch B leave', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('employee_requests', 'request_id'), 10, true);

INSERT INTO regional_minimum_wages (regional_minimum_wage_id, wage_name, minimum_hourly_rate, effective_from, status, created_by, created_at) OVERRIDING SYSTEM VALUE VALUES
(3, 'Region 1 New Min Wage', 35000, '2026-12-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now())
ON CONFLICT DO NOTHING;

INSERT INTO payroll_periods (payroll_period_id, branch_id, branch_name_snapshot, schedule_week_id, period_code, period_name, start_date, end_date, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 'QA Branch A', 1, 'PAY-1-20261207', 'QA Dec Week 1', '2026-12-07', '2026-12-13', 'DRAFT', '40000000-0000-0000-0000-000000000006', now(), now()),
(2, 1, 'QA Branch A', 4, 'PAY-1-20261130', 'QA Nov Week 4', '2026-11-30', '2026-12-06', 'OPEN', '40000000-0000-0000-0000-000000000006', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('payroll_periods', 'payroll_period_id'), 10, true);
