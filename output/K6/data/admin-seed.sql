INSERT INTO working_time_rules (working_time_rule_id, rule_name, max_daily_minutes, max_weekly_minutes, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Work Rule', 480, 2400, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('working_time_rules', 'working_time_rule_id'), 10, true);

INSERT INTO attendance_rules (attendance_rule_id, rule_name, check_in_before_minutes, check_in_grace_minutes, check_out_grace_minutes, check_out_after_minutes, max_attendance_distance_meters, effective_from, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Attendance Rule', 30, 15, 15, 30, 15, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('attendance_rules', 'attendance_rule_id'), 10, true);

INSERT INTO holiday_pay_rules (holiday_pay_rule_id, rule_name, pay_multiplier, effective_from, status, created_by, created_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Baseline Holiday Rule', 3.00, '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('holiday_pay_rules', 'holiday_pay_rule_id'), 10, true);

INSERT INTO product_categories (category_id, category_name, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'Beverages', 'ACTIVE', now(), now()),
(2, 'Snacks', 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('product_categories', 'category_id'), 10, true);

INSERT INTO products (product_id, category_id, branch_id, product_code, product_name, price, status, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 1, 'COFFEE-01', 'Iced Coffee', 25000, 'ACTIVE', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('products', 'product_id'), 10, true);

INSERT INTO employment_contracts (contract_id, contract_number, user_id, branch_id, region_id, hourly_rate, start_date, employee_position_snapshot, employee_full_name_snapshot, employee_phone_snapshot, employee_address_snapshot, employee_identity_no_snapshot, branch_name_snapshot, branch_address_snapshot, region_name_snapshot, status, approved_at, staff_accepted_at, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 'CTR-QA-001', '40000000-0000-0000-0000-000000000004', 1, 1, 30000, '2026-01-01', 'STAFF', 'QA Staff A', '0900000004', 'QA Addr', '001095000004', 'QA Branch A', '123 QA Street A', 'Region 1', 'ACTIVE', now(), now(), '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('employment_contracts', 'contract_id'), 10, true);

INSERT INTO work_schedule_weeks (schedule_week_id, branch_id, week_start_date, week_end_date, registration_deadline, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, '2026-12-07', '2026-12-13', '2026-12-06T23:59:59Z', 'PUBLISHED', '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('work_schedule_weeks', 'schedule_week_id'), 10, true);

INSERT INTO payroll_periods (payroll_period_id, branch_id, branch_name_snapshot, schedule_week_id, period_code, period_name, start_date, end_date, status, created_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, 1, 'QA Branch A', 1, 'PAY-1-20261207', 'QA Dec Week 1', '2026-12-07', '2026-12-13', 'DRAFT', '40000000-0000-0000-0000-000000000006', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('payroll_periods', 'payroll_period_id'), 10, true);

INSERT INTO employee_rewards_compensation (reward_compensation_id, user_id, payroll_period_id, adjustment_type, adjustment_name, amount, reason, approval_status, adjustment_date, created_by, created_at, is_deleted, revision_no) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 'REWARD', 'Good Service', 50000, 'Customer praise', 'PENDING', '2026-12-07', '40000000-0000-0000-0000-000000000002', now(), false, 1),
(2, '40000000-0000-0000-0000-000000000004', 1, 'PENALTY', 'Uniform Issue', 20000, 'Missing badge', 'PENDING', '2026-12-07', '40000000-0000-0000-0000-000000000002', now(), false, 1)
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('employee_rewards_compensation', 'reward_compensation_id'), 10, true);

INSERT INTO staff_salary_history (salary_history_id, user_id, contract_id, hourly_rate, change_type, effective_from, status, created_by, created_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 30000, 'INITIAL', '2026-01-01', 'ACTIVE', '40000000-0000-0000-0000-000000000001', now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('staff_salary_history', 'salary_history_id'), 10, true);

INSERT INTO salary_change_requests (salary_change_request_id, user_id, branch_id, current_salary_history_id, proposed_hourly_rate, proposed_effective_from, reason, status, requested_by, created_at, updated_at) OVERRIDING SYSTEM VALUE VALUES
(1, '40000000-0000-0000-0000-000000000004', 1, 1, 35000, '2027-02-01', 'Annual review increase', 'PENDING', '40000000-0000-0000-0000-000000000002', now(), now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('salary_change_requests', 'salary_change_request_id'), 10, true);
