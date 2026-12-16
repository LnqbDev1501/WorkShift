INSERT INTO users (user_id, role_id, branch_id, full_name, gender, date_of_birth, avatar_url, address, identity_no, email, phone, status, created_at, updated_at, has_password) VALUES
('40000000-0000-0000-0000-000000000010', 3, 1, 'Inactive Staff', 'Male', '1999-01-01', 'https://res.cloudinary.com/workshift/image/upload/v1/default.jpg', 'QA Addr', '001099000010', 'inactive@workshift.com', '0900000010', 'INACTIVE', now(), now(), true),
('40000000-0000-0000-0000-000000000011', 3, 1, 'Pending Staff', 'Female', '1999-02-02', 'https://res.cloudinary.com/workshift/image/upload/v1/default.jpg', 'QA Addr', '001099000011', 'pending@workshift.com', '0900000011', 'PENDING', now(), now(), false)
ON CONFLICT DO NOTHING;

INSERT INTO notifications (notification_id, title, content, notification_type, created_by, created_at, updated_at, is_deleted, target_type, target_branch_id, channels, target_roles) VALUES
(1, 'System Maintenance', 'Scheduled maintenance tonight.', 'SYSTEM', '40000000-0000-0000-0000-000000000001', now(), now(), false, 'ALL', NULL, ARRAY['IN_APP'], ARRAY['ADMIN','MANAGER','STAFF','ACCOUNTANT']),
(2, 'Branch A Notice', 'Branch A meeting at 9 AM.', 'SHIFT', '40000000-0000-0000-0000-000000000002', now(), now(), false, 'BRANCH', 1, ARRAY['IN_APP'], ARRAY['STAFF']),
(3, 'Staff B Notice', 'Private to Staff B.', 'SHIFT', '40000000-0000-0000-0000-000000000003', now(), now(), false, 'BRANCH', 2, ARRAY['IN_APP'], ARRAY['STAFF'])
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('notifications', 'notification_id'), 10, true);

INSERT INTO user_notifications (user_notification_id, notification_id, user_id, is_read, is_deleted, created_at) VALUES
(1, 1, '40000000-0000-0000-0000-000000000004', false, false, now()),
(2, 2, '40000000-0000-0000-0000-000000000004', false, false, now()),
(3, 3, '40000000-0000-0000-0000-000000000005', false, false, now())
ON CONFLICT DO NOTHING;
SELECT setval(pg_get_serial_sequence('user_notifications', 'user_notification_id'), 10, true);
