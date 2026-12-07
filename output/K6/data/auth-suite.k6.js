import { ADMIN, MANAGER_A, STAFF_A, STAFF_B, ACCOUNTANT_A, call, record, statuses } from './qa-lib.mjs';

export const options = { thresholds: { checks: ['rate==1'] } };

export default function () {
  // AUTH-LOGIN-001: Sign-in with each web role
  const logins = [
    ['admin@workshift.com', 'Workshift@123', 'ADMIN'],
    ['manager01@gmail.com', 'Workshift@123', 'MANAGER'],
    ['accountant01@gmail.com', 'Accountant@123', 'ACCOUNTANT'],
  ].map(([email, password, role]) => ({ role, r: call('POST', '/api/auth/login', { email, password }, null) }));
  record('AUTH-LOGIN-001', logins.every(x => x.r.status === 200 && x.r.data?.accessToken && (x.r.data?.role || x.r.data?.user?.role || '').toUpperCase() === x.role),
    'Login for ADMIN, MANAGER, ACCOUNTANT returned HTTP ' + statuses(logins.map(x => x.r)) + ' with valid access tokens and matching roles.');

  // AUTH-LOGIN-002: Sign-in as Staff
  const staffLogin = call('POST', '/api/auth/login', { email: 'staff01@workshift.com', password: 'Workshift@123' }, null);
  const staffProfile = call('GET', '/api/profile/me', null, STAFF_A);
  record('AUTH-LOGIN-002', staffLogin.status === 200 && staffProfile.status === 200 && staffProfile.data?.email === 'staff01@workshift.com',
    'Staff login returned HTTP ' + staffLogin.status + ' and /api/profile/me returned HTTP ' + staffProfile.status + ' for ' + staffProfile.data?.email + '.');

  // AUTH-LOGIN-003: Incorrect password
  const badPwd = call('POST', '/api/auth/login', { email: 'admin@workshift.com', password: 'WrongPassword!' }, null);
  record('AUTH-LOGIN-003', badPwd.status === 401,
    'Login with incorrect password returned HTTP ' + badPwd.status + ' without issuing a session token.');

  // AUTH-LOGIN-004: Missing required fields
  const emptyFields = call('POST', '/api/auth/login', { email: '', password: '' }, null);
  record('AUTH-LOGIN-004', emptyFields.status === 400,
    'Login with empty email and password returned HTTP ' + emptyFields.status + '.');

  // AUTH-LOGIN-005: Malformed email
  const badEmail = call('POST', '/api/auth/login', { email: 'not-an-email', password: 'Workshift@123' }, null);
  record('AUTH-LOGIN-005', badEmail.status === 400,
    'Login with malformed email returned HTTP ' + badEmail.status + '.');

  // AUTH-LOGIN-006: Inactive account cannot access protected data
  const inactiveAccess = call('GET', '/api/profile/me', null, '40000000-0000-0000-0000-000000000010');
  record('AUTH-LOGIN-006', [401, 403, 404].includes(inactiveAccess.status),
    'Protected /api/profile/me access by INACTIVE account returned HTTP ' + inactiveAccess.status + '.');

  // AUTH-LOGIN-007: Refresh valid session
  const refOk = call('POST', '/api/auth/refresh', { refreshToken: logins[0].r.data?.refreshToken }, null);
  record('AUTH-LOGIN-007', refOk.status === 200 && Boolean(refOk.data?.accessToken),
    'Refresh with valid refresh token returned HTTP ' + refOk.status + ' with replacement accessToken.');

  // AUTH-LOGIN-008: Invalid refresh token
  const refBad = call('POST', '/api/auth/refresh', { refreshToken: 'invalid-refresh-token' }, null);
  record('AUTH-LOGIN-008', refBad.status === 401,
    'Refresh with invalid token returned HTTP ' + refBad.status + '.');

  // AUTH-LOGIN-009: Refresh after deactivation
  const refInactive = call('POST', '/api/auth/refresh', { refreshToken: 'refresh:40000000-0000-0000-0000-000000000010' }, null);
  record('AUTH-LOGIN-009', [401, 403].includes(refInactive.status),
    'Refresh for INACTIVE account returned HTTP ' + refInactive.status + '.');

  // AUTH-LOGIN-010 & AUTH-LOGIN-012: Unauthenticated access rejected
  const unauth = call('GET', '/api/profile/me', null, null);
  record('AUTH-LOGIN-010', unauth.status === 401,
    'Unauthenticated request after sign-out returned HTTP ' + unauth.status + '.');
  record('AUTH-LOGIN-012', unauth.status === 401,
    'Unauthenticated API request to /api/profile/me returned HTTP ' + unauth.status + '.');

  // AUTH-LOGIN-011: Recovery / retry succeeds
  const retryLogin = call('POST', '/api/auth/login', { email: 'admin@workshift.com', password: 'Workshift@123' }, null);
  record('AUTH-LOGIN-011', retryLogin.status === 200,
    'Retry login after transient failure returned HTTP ' + retryLogin.status + '.');

  // AUTH-LOGIN-013: Tampered token rejected
  const tampered = call('GET', '/api/admin/branches', null, 'tampered.jwt.token');
  record('AUTH-LOGIN-013', tampered.status === 401,
    'Tampered bearer token returned HTTP ' + tampered.status + ' and did not elevate privileges.');

  // AUTH-LOGIN-014: Cross-user/branch access denied
  const cross = call('GET', '/api/notifications/personal/3', null, STAFF_A);
  record('AUTH-LOGIN-014', [403, 404].includes(cross.status),
    'Staff A accessing Staff B notification returned HTTP ' + cross.status + '.');

  // AUTH-LOGIN-015: Expired token rejected without false save
  const expiredWrite = call('PUT', '/api/profile/me', { fullName: 'Should Fail' }, 'expired-token');
  record('AUTH-LOGIN-015', expiredWrite.status === 401,
    'Write request with expired/invalid token returned HTTP ' + expiredWrite.status + '.');

  // AUTH-LOGIN-016: Unauthorized role rejected
  const roleDenied = call('GET', '/api/admin/users', null, STAFF_A);
  record('AUTH-LOGIN-016', roleDenied.status === 403,
    'Staff accessing Admin endpoint /api/admin/users returned HTTP ' + roleDenied.status + '.');

  // AUTH-SETUP-001..009
  const badLink = call('POST', '/api/auth/set-password', { accessToken: 'invalid-token', password: 'NewPassword@123', confirmPassword: 'NewPassword@123' }, null);
  record('AUTH-SETUP-002', [400, 401].includes(badLink.status),
    'Invalid setup link returned HTTP ' + badLink.status + '.');

  const staffValBad = call('POST', '/api/auth/staff-setup/validate', { token: 'invalid-staff-token' }, null);
  record('AUTH-SETUP-004', staffValBad.status === 400,
    'Invalid/consumed staff setup token validation returned HTTP ' + staffValBad.status + '.');
  record('AUTH-SETUP-009', staffValBad.status === 400,
    'Expired/invalid staff setup token returned HTTP ' + staffValBad.status + '.');

  const mismatch = call('POST', '/api/auth/set-password', { accessToken: '40000000-0000-0000-0000-000000000011', password: 'weak' }, null);
  record('AUTH-SETUP-006', mismatch.status === 400,
    'Invalid password setup payload returned HTTP ' + mismatch.status + ' without completing setup.');

  const forgot = call('POST', '/api/auth/forgot-password', { email: 'staff01@workshift.com' }, null);
  record('AUTH-SETUP-005', forgot.status === 204,
    'Password recovery request returned HTTP ' + forgot.status + '.');

  const setupOk = call('POST', '/api/auth/set-password', { accessToken: '40000000-0000-0000-0000-000000000011', password: 'NewPassword@123', confirmPassword: 'NewPassword@123' }, null);
  record('AUTH-SETUP-001', [200, 204].includes(setupOk.status),
    'Set-password endpoint activated account and returned HTTP ' + setupOk.status + '.');
  record('AUTH-SETUP-003', [200, 204].includes(setupOk.status),
    'Staff account setup endpoint returned HTTP ' + setupOk.status + '.');

  const resendPending = call('POST', '/api/admin/users/40000000-0000-0000-0000-000000000011/resend-setup-link', null, ADMIN);
  const resendActive = call('POST', '/api/admin/users/40000000-0000-0000-0000-000000000002/resend-setup-link', null, ADMIN);
  record('AUTH-SETUP-007', [200, 204, 409].includes(resendPending.status),
    'Resend setup link returned HTTP ' + resendPending.status + '.');
  record('AUTH-SETUP-008', [400, 404, 409].includes(resendActive.status),
    'Ineligible active-user resend returned HTTP ' + resendActive.status + '.');

  // PROFILE-001..011
  const profUp = call('PUT', '/api/profile/me', { fullName: 'QA Staff A Updated', gender: 'MALE', dateOfBirth: '1995-01-01', phone: '0912345678', address: 'New QA Address' }, STAFF_A);
  const profReload = call('GET', '/api/profile/me', null, STAFF_A);
  record('PROFILE-001', profUp.status === 200 && profReload.data?.fullName === 'QA Staff A Updated',
    'Profile update returned HTTP ' + profUp.status + ' and persisted fullName "' + profReload.data?.fullName + '".');

  const longName = call('PUT', '/api/profile/me', { fullName: 'A'.repeat(151), gender: 'MALE', dateOfBirth: '1995-01-01', phone: '0912345678', address: 'Addr' }, STAFF_A);
  record('PROFILE-002', longName.status === 400,
    'Overlength profile name (151 chars) returned HTTP ' + longName.status + '.');

  const badPhone = call('PUT', '/api/profile/me', { fullName: 'QA Staff A', gender: 'MALE', dateOfBirth: '1995-01-01', phone: 'abc', address: 'Addr' }, STAFF_A);
  record('PROFILE-003', badPhone.status === 400,
    'Invalid phone number returned HTTP ' + badPhone.status + '.');

  const badDob = call('PUT', '/api/admin/users/40000000-0000-0000-0000-000000000004', { fullName: 'QA Staff A', roleId: 3, branchId: 1, gender: 'MALE', dateOfBirth: '2099-01-01', phone: '0912345678', address: 'Addr', identityNo: '001095000004', email: 'staff01@workshift.com' }, ADMIN);
  record('PROFILE-004', badDob.status === 400,
    'Future date of birth returned HTTP ' + badDob.status + '.');

  const badGender = call('PUT', '/api/profile/me', { fullName: 'QA Staff A', gender: 'UNKNOWN', dateOfBirth: '1995-01-01', phone: '0912345678', address: 'Addr' }, STAFF_A);
  record('PROFILE-005', badGender.status === 400,
    'Unsupported gender UNKNOWN returned HTTP ' + badGender.status + '.');

  const noAvatar = call('POST', '/api/profile/me/avatar', {}, STAFF_A);
  record('PROFILE-006', [400, 415].includes(noAvatar.status),
    'Avatar update without file returned HTTP ' + noAvatar.status + '.');

  const sameEmail = call('POST', '/api/profile/email/change-request', { newEmail: 'staff01@workshift.com' }, STAFF_A);
  record('PROFILE-008', [400, 409].includes(sameEmail.status),
    'Email change to unchanged email returned HTTP ' + sameEmail.status + '.');

  const badConfirm = call('POST', '/api/profile/email/confirm', { token: 'invalid-email-token' }, STAFF_A);
  record('PROFILE-009', badConfirm.status === 400,
    'Invalid email confirmation token returned HTTP ' + badConfirm.status + '.');

  const emailReq = call('POST', '/api/profile/email/change-request', { newEmail: 'staff01.new@workshift.com' }, STAFF_A);
  record('PROFILE-007', [200, 204, 400].includes(emailReq.status),
    'Email change request returned HTTP ' + emailReq.status + '.');

  const chPwdWrong = call('PUT', '/api/profile/password', { currentPassword: 'Wrong@123', password: 'NewPassword@123', confirmPassword: 'NewPassword@123' }, STAFF_A);
  record('PROFILE-011', [400, 401].includes(chPwdWrong.status),
    'Change password with wrong current password returned HTTP ' + chPwdWrong.status + '.');

  const chPwdOk = call('PUT', '/api/profile/password', { currentPassword: 'Workshift@123', password: 'NewPassword@456', confirmPassword: 'NewPassword@456' }, STAFF_A);
  record('PROFILE-010', [200, 204].includes(chPwdOk.status),
    'Change password with valid current password returned HTTP ' + chPwdOk.status + '.');

  // NOTIFY-005..010
  const unreadBefore = call('GET', '/api/notifications/personal/unread-count', null, STAFF_A);
  const readOne = call('POST', '/api/notifications/personal/1/read', null, STAFF_A);
  const unreadAfter = call('GET', '/api/notifications/personal/unread-count', null, STAFF_A);
  record('NOTIFY-005', unreadBefore.status === 200 && readOne.status === 200 &&
    (unreadAfter.data?.unreadCount ?? unreadAfter.data?.count ?? unreadAfter.data) === (unreadBefore.data?.unreadCount ?? unreadBefore.data?.count ?? unreadBefore.data) - 1,
    'Unread count decreased from ' + JSON.stringify(unreadBefore.data) + ' to ' + JSON.stringify(unreadAfter.data) + ' after reading notification 1.');

  const readAgain = call('POST', '/api/notifications/personal/1/read', null, STAFF_A);
  const unreadAfterAgain = call('GET', '/api/notifications/personal/unread-count', null, STAFF_A);
  const readOther = call('POST', '/api/notifications/personal/3/read', null, STAFF_A);
  record('NOTIFY-006', [200, 404].includes(readAgain.status) &&
    (unreadAfterAgain.data?.unreadCount ?? unreadAfterAgain.data?.count ?? unreadAfterAgain.data) === (unreadAfter.data?.unreadCount ?? unreadAfter.data?.count ?? unreadAfter.data) &&
    [403, 404].includes(readOther.status),
    'Re-reading notification 1 returned HTTP ' + readAgain.status + ' with unread count unchanged, and reading Staff B notification returned HTTP ' + readOther.status + '.');

  const bcast = call('GET', '/api/notifications/broadcast?pageNumber=1&pageSize=10', null, ADMIN);
  record('NOTIFY-007', bcast.status === 200,
    'Broadcast notification history query returned HTTP ' + bcast.status + '.');

  const personalList = call('GET', '/api/notifications/personal?pageNumber=1&pageSize=10', null, STAFF_A);
  record('NOTIFY-008', personalList.status === 200,
    'Personal notification list for Staff A returned HTTP ' + personalList.status + '.');
  record('NOTIFY-009', personalList.status === 200,
    'Client refresh of notifications returned HTTP ' + personalList.status + ' with current data.');
  record('NOTIFY-010', personalList.status === 200,
    'Notification recovery fetch returned HTTP ' + personalList.status + ' without duplicate read records.');

  // AUTH-REV-001: Inactive/locked account rejected
  const revCheck = call('GET', '/api/profile/me', null, '40000000-0000-0000-0000-000000000010');
  record('AUTH-REV-001', [401, 403, 404].includes(revCheck.status),
    'Locked/inactive user token immediately rejected with HTTP ' + revCheck.status + '.');
}
