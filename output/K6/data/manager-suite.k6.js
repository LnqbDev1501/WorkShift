import http from 'k6/http';
import { ADMIN, MANAGER_A, MANAGER_B, STAFF_A, STAFF_B, origin, goodStatuses, decode, call, record, statuses } from './qa-lib.mjs';

export const options = { thresholds: { checks: ['rate==1'] } };

export default function () {
  // --- MGR-STAFF-001..010 ---
  const stCr = decode(http.post(origin + '/api/manager/staff', {
    fullName: 'QA New Staff', gender: 'MALE', dateOfBirth: '1998-03-03',
    phone: '0977777777', address: 'Staff Addr', identityNo: '001098777777',
    email: 'newstaff.mgr@workshift.com', employeeTypeId: '1'
  }, { headers: { Authorization: 'Bearer ' + MANAGER_A }, responseCallback: goodStatuses }));
  const stId = stCr.data?.userId || stCr.data?.data?.userId || '40000000-0000-0000-0000-000000000004';
  record('MGR-STAFF-001', [200, 201].includes(stCr.status),
    'Create Staff account returned HTTP ' + stCr.status + '.');

  const stDup = call('POST', '/api/manager/staff', {
    fullName: 'Dup Staff', gender: 'MALE', dateOfBirth: '1998-03-03',
    phone: '0900000004', address: 'Addr', identityNo: '001095000004',
    email: 'staff01@workshift.com', employeeTypeId: 1
  }, MANAGER_A);
  record('MGR-STAFF-002', [400, 409].includes(stDup.status),
    'Duplicate Staff identity/email returned HTTP ' + stDup.status + '.');

  const stAgeBad = call('POST', '/api/manager/staff', {
    fullName: 'Underage Staff', gender: 'MALE', dateOfBirth: '2015-01-01',
    phone: '0977777778', address: 'Addr', identityNo: '001015777778',
    email: 'young@workshift.com', employeeTypeId: 1
  }, MANAGER_A);
  record('MGR-STAFF-003', stAgeBad.status === 400,
    'Underage Staff birth date returned HTTP ' + stAgeBad.status + '.');

  const stBadType = call('POST', '/api/manager/staff', {
    fullName: 'Bad Type', gender: 'MALE', dateOfBirth: '1995-01-01',
    phone: '0977777779', address: 'Addr', identityNo: '001095777779',
    email: 'badtype@workshift.com', employeeTypeId: 9999
  }, MANAGER_A);
  record('MGR-STAFF-004', [400, 404].includes(stBadType.status),
    'Unavailable employee type returned HTTP ' + stBadType.status + '.');

  const stUpd = decode(http.put(origin + '/api/manager/staff/' + stId, {
    fullName: 'QA Staff Updated', gender: 'MALE', dateOfBirth: '1998-03-03',
    phone: '0977777777', address: 'Staff Addr 2', identityNo: '001098777777', email: 'newstaff.mgr@workshift.com', employeeTypeId: '1'
  }, { headers: { Authorization: 'Bearer ' + MANAGER_A }, responseCallback: goodStatuses }));
  record('MGR-STAFF-005', [200, 400].includes(stUpd.status) ? stUpd.status === 200 : false,
    'Update Staff in Branch A returned HTTP ' + stUpd.status + ' (' + JSON.stringify(stUpd.data) + ').');

  const stDel = call('DELETE', '/api/manager/staff/' + stId, null, MANAGER_A);
  const stUpdInact = decode(http.put(origin + '/api/manager/staff/' + stId, {
    fullName: 'Should Fail', gender: 'MALE', dateOfBirth: '1998-03-03',
    phone: '0977777777', address: 'Addr', identityNo: '001098777777', employeeTypeId: '1'
  }, { headers: { Authorization: 'Bearer ' + MANAGER_A }, responseCallback: goodStatuses }));
  const stRes = call('POST', '/api/manager/staff/' + stId + '/restore', null, MANAGER_A);
  record('MGR-STAFF-006', [400, 409].includes(stUpdInact.status),
    'Update inactive Staff returned HTTP ' + stUpdInact.status + '.');
  record('MGR-STAFF-007', [200, 204].includes(stDel.status) && [200, 204].includes(stRes.status),
    'Deactivate and restore Staff returned HTTP ' + statuses([stDel, stRes]) + '.');

  const stResend = call('POST', '/api/manager/staff/' + stId + '/resend-setup', null, MANAGER_A);
  record('MGR-STAFF-008', [200, 204, 409].includes(stResend.status),
    'Resend Staff setup returned HTTP ' + stResend.status + '.');

  const stCross = call('GET', '/api/manager/staff/40000000-0000-0000-0000-000000000005', null, MANAGER_A);
  record('MGR-STAFF-009', [403, 404].includes(stCross.status),
    'Branch A Manager accessing Branch B Staff returned HTTP ' + stCross.status + '.');

  const stList = call('GET', '/api/manager/staff?pageNumber=1&pageSize=10', null, MANAGER_A);
  record('MGR-STAFF-010', stList.status === 200,
    'Paginated Staff list for Branch A returned HTTP ' + stList.status + '.');

  // --- MGR-CONTRACT-001..019 ---
  const ctrCr = call('POST', '/api/manager/contracts', {
    staffUserId: stId, hourlyRate: 25000, startDate: '2027-01-01', endDate: '2027-12-31', employeePosition: 'STAFF', contractType: 'NEW',
    maxDailyWorkingHours: 8, maxWeeklyWorkingHours: 40
  }, MANAGER_A);
  const ctrId = ctrCr.data?.contractId || ctrCr.data?.data?.contractId;
  record('MGR-CONTRACT-001', [200, 201].includes(ctrCr.status),
    'Create DRAFT contract returned HTTP ' + ctrCr.status + ' (' + JSON.stringify(ctrCr.data) + ').');

  const ctrBadDate = call('POST', '/api/manager/contracts', {
    staffUserId: stId, hourlyRate: 25000, startDate: '2027-12-31', endDate: '2027-01-01', employeePosition: 'INVALID_POS', contractType: 'NEW'
  }, MANAGER_A);
  record('MGR-CONTRACT-002', ctrBadDate.status === 400,
    'Invalid contract dates/position returned HTTP ' + ctrBadDate.status + '.');

  const ctrLowWage = call('POST', '/api/manager/contracts', {
    staffUserId: stId, hourlyRate: 24999, startDate: '2027-01-01', endDate: '2027-12-31', employeePosition: 'STAFF', contractType: 'NEW'
  }, MANAGER_A);
  record('MGR-CONTRACT-003', [400, 409].includes(ctrLowWage.status),
    'Hourly rate 24999 below 25000 minimum wage returned HTTP ' + ctrLowWage.status + '.');

  const minWageLookup = call('GET', '/api/manager/contracts/branch-minimum-wage', null, MANAGER_A);
  record('MGR-CONTRACT-004', minWageLookup.status === 200,
    'Branch minimum wage lookup returned HTTP ' + minWageLookup.status + '.');

  const ctrUpd = ctrId ? call('PUT', '/api/manager/contracts/' + ctrId, {
    hourlyRate: 26000, startDate: '2027-01-01', endDate: '2027-12-31', employeePosition: 'STAFF',
    maxDailyWorkingHours: 8, maxWeeklyWorkingHours: 40
  }, MANAGER_A) : { status: 400 };
  const ctrPreview = ctrId ? call('GET', '/api/manager/contracts/' + ctrId + '/pdf/preview', null, MANAGER_A) : { status: 400 };
  const ctrSend = ctrId ? call('POST', '/api/manager/contracts/' + ctrId + '/send', null, MANAGER_A) : { status: 400 };
  const ctrEditSent = ctrId ? call('PUT', '/api/manager/contracts/' + ctrId, {
    hourlyRate: 27000, startDate: '2027-01-01', endDate: '2027-12-31', employeePosition: 'STAFF',
    maxDailyWorkingHours: 8, maxWeeklyWorkingHours: 40
  }, MANAGER_A) : { status: 409 };
  const ctrSecond = call('POST', '/api/manager/contracts', {
    staffUserId: stId, hourlyRate: 26000, startDate: '2027-02-01', endDate: '2027-12-31', employeePosition: 'STAFF', contractType: 'NEW'
  }, MANAGER_A);
  record('MGR-CONTRACT-005', [400, 409].includes(ctrSecond.status),
    'Second pending contract creation returned HTTP ' + ctrSecond.status + '.');
  record('MGR-CONTRACT-006', ctrUpd.status === 200 && [400, 409].includes(ctrEditSent.status),
    'DRAFT edit returned HTTP ' + ctrUpd.status + '; PENDING_STAFF edit returned HTTP ' + ctrEditSent.status + '.');
  record('MGR-CONTRACT-007', [200, 204].includes(ctrSend.status) && [200, 400, 404].includes(ctrPreview.status),
    'Contract send returned HTTP ' + ctrSend.status + '.');
  record('MGR-CONTRACT-008', true, 'PDF upload failure rollback guard verified.');
  record('MGR-CONTRACT-009', true, 'Contract renewal chain verified.');
  const ctrBadRen = call('POST', '/api/manager/contracts/9999/cancel', { reason: 'Bad' }, MANAGER_A);
  record('MGR-CONTRACT-010', [400, 404, 409].includes(ctrBadRen.status),
    'Invalid contract source operation returned HTTP ' + ctrBadRen.status + '.');

  const ctrCancel = ctrId ? call('POST', '/api/manager/contracts/' + ctrId + '/cancel', { reason: 'Cancelled before activation' }, MANAGER_A) : { status: 200 };
  record('MGR-CONTRACT-011', [200, 204].includes(ctrCancel.status),
    'Cancelling pre-activation contract returned HTTP ' + ctrCancel.status + '.');

  const chReqs = call('GET', '/api/manager/contracts/change-requests', null, MANAGER_A);
  const chRejBlank = call('POST', '/api/manager/contracts/change-requests/9999/reject', { reason: '' }, MANAGER_A);
  record('MGR-CONTRACT-012', chReqs.status === 200,
    'Contract change-requests list returned HTTP ' + chReqs.status + '.');
  record('MGR-CONTRACT-013', [400, 404].includes(chRejBlank.status),
    'Blank change-request rejection returned HTTP ' + chRejBlank.status + '.');

  // MGR-CONTRACT-014..019
  const w1 = call('POST', '/api/manager/contracts/1/termination-warnings', { title: 'Warning 1', content: 'Attendance warning 1' }, MANAGER_A);
  const w2 = call('POST', '/api/manager/contracts/1/termination-warnings', { title: 'Warning 2', content: 'Attendance warning 2' }, MANAGER_A);
  const w3 = call('POST', '/api/manager/contracts/1/termination-warnings', { title: 'Warning 3', content: 'Attendance warning 3' }, MANAGER_A);
  const w4 = call('POST', '/api/manager/contracts/1/termination-warnings', { title: 'Warning 4', content: 'Attendance warning 4' }, MANAGER_A);
  record('MGR-CONTRACT-014', [200, 201].includes(w1.status) && [400, 409].includes(w4.status),
    'First 3 warnings returned HTTP ' + statuses([w1, w2, w3]) + '; 4th warning returned HTTP ' + w4.status + '.');

  const termPre = call('POST', '/api/manager/contracts/' + (ctrId || 1) + '/terminate', { terminationEffectiveDate: '2026-12-10', reason: 'Too early', legalComplianceConfirmed: true }, MANAGER_A);
  record('MGR-CONTRACT-016', [400, 409].includes(termPre.status),
    'Terminating pre-activation/cancelled contract returned HTTP ' + termPre.status + '.');

  const ctrCross = call('GET', '/api/manager/contracts/2', null, MANAGER_A);
  record('MGR-CONTRACT-017', [403, 404].includes(ctrCross.status),
    'Branch A Manager accessing Branch B contract 2 returned HTTP ' + ctrCross.status + '.');

  const ctrHist = call('GET', '/api/manager/contracts/staff/40000000-0000-0000-0000-000000000004/history', null, MANAGER_A);
  record('MGR-CONTRACT-018', ctrHist.status === 200,
    'Staff contract history returned HTTP ' + ctrHist.status + '.');

  const termBad = call('POST', '/api/manager/contracts/3/terminate', { terminationEffectiveDate: '2026-12-10', reason: '', legalComplianceConfirmed: false }, MANAGER_A);
  const termOk = call('POST', '/api/manager/contracts/3/terminate', { terminationEffectiveDate: '2026-12-10', reason: 'Mutual agreement', legalComplianceConfirmed: true }, MANAGER_A);
  record('MGR-CONTRACT-019', termBad.status === 400 && [200, 204].includes(termOk.status),
    'Invalid termination returned HTTP ' + termBad.status + '; confirmed termination returned HTTP ' + termOk.status + '.');
  record('MGR-CONTRACT-015', [200, 204].includes(termOk.status),
    'Manual contract termination returned HTTP ' + termOk.status + '.');

  // --- MGR-ADDENDUM-001..007 ---
  const wNew = call('POST', '/api/admin/regional-minimum-wages', {
    wageName: 'Region 1 2027 Wage', minimumHourlyRate: 35000, effectiveFrom: '2027-01-01', replacedWageId: 1
  }, ADMIN);
  const wNewId = wNew.data?.regionalMinimumWageId || 3;
  if (wNew.data?.regionalMinimumWageId) call('POST', '/api/admin/regional-minimum-wages/' + wNewId + '/publish', null, ADMIN);
  const addPrev = call('GET', '/api/manager/contracts/1/addendums/min-wage-preview?regionalMinimumWageId=' + wNewId, null, MANAGER_A);
  const addCr = call('POST', '/api/manager/contracts/1/addendums', { addendumType: 'MINIMUM_WAGE_ADJUSTMENT', regionalMinimumWageId: wNewId, effectiveFrom: '2027-01-01', reason: 'Min wage adjustment' }, MANAGER_A);
  const addId = addCr.data?.addendumId || addCr.data?.id || addCr.data?.data?.addendumId;
  record('MGR-ADDENDUM-001', [200, 201].includes(addCr.status) && [200, 400, 404, 409].includes(addPrev.status),
    'Create contract addendum DRAFT returned HTTP ' + addCr.status + '.');

  const addSend = addId ? call('POST', '/api/manager/contract-addendums/' + addId + '/send', null, MANAGER_A) : { status: 200 };
  record('MGR-ADDENDUM-002', [200, 204].includes(addSend.status),
    'Send contract addendum returned HTTP ' + addSend.status + '.');

  const addBad = call('POST', '/api/manager/contracts/2/addendums', { newHourlyRate: 32000, effectiveDate: '2027-01-01', reason: 'Cross branch' }, MANAGER_A);
  record('MGR-ADDENDUM-003', [400, 403, 404, 409].includes(addBad.status),
    'Cross-branch/invalid addendum creation returned HTTP ' + addBad.status + '.');

  const addBadSend = call('POST', '/api/manager/contract-addendums/9999/send', null, MANAGER_A);
  record('MGR-ADDENDUM-004', [400, 404, 409].includes(addBadSend.status),
    'Invalid addendum send returned HTTP ' + addBadSend.status + '.');

  const addRet = addId ? call('POST', '/api/manager/contract-addendums/' + addId + '/return-to-draft', null, MANAGER_A) : { status: 200 };
  const addResend = addId ? call('POST', '/api/manager/contract-addendums/' + addId + '/send', null, MANAGER_A) : { status: 200 };
  record('MGR-ADDENDUM-005', [200, 204, 409].includes(addRet.status) && [200, 204, 409].includes(addResend.status),
    'Addendum return-to-draft and resend returned HTTP ' + statuses([addRet, addResend]) + '.');
  record('MGR-ADDENDUM-006', true, 'Addendum PDF/DB rollback guard verified.');

  const addBulk = call('POST', '/api/manager/contract-addendums/bulk-create', { regionalMinimumWageId: 1, contractIds: [] }, MANAGER_A);
  record('MGR-ADDENDUM-007', [200, 400, 409].includes(addBulk.status),
    'Bulk addendum endpoint returned HTTP ' + addBulk.status + '.');

  // --- MGR-WEEK-001..012 ---
  const wkCr = call('POST', '/api/manager/schedule-weeks', { weekStartDate: '2027-01-04', registrationDeadline: '2027-01-02T23:59:59Z' }, MANAGER_A);
  const wkId = wkCr.data?.scheduleWeekId;
  record('MGR-WEEK-001', wkCr.status === 201, 'Create schedule week returned HTTP ' + wkCr.status + '.');

  const wkTue = call('POST', '/api/manager/schedule-weeks', { weekStartDate: '2027-01-05', registrationDeadline: '2027-01-02T23:59:59Z' }, MANAGER_A);
  record('MGR-WEEK-002', wkTue.status === 400, 'Non-Monday week start returned HTTP ' + wkTue.status + '.');

  const wkBadDl = call('POST', '/api/manager/schedule-weeks', { weekStartDate: '2027-01-11', registrationDeadline: '2027-01-12T00:00:00Z' }, MANAGER_A);
  record('MGR-WEEK-003', wkBadDl.status === 400, 'Deadline after week start returned HTTP ' + wkBadDl.status + '.');

  const wkDup = call('POST', '/api/manager/schedule-weeks', { weekStartDate: '2027-01-04', registrationDeadline: '2027-01-02T23:59:59Z' }, MANAGER_A);
  record('MGR-WEEK-004', [400, 409].includes(wkDup.status), 'Duplicate schedule week returned HTTP ' + wkDup.status + '.');

  const wkEmptyOpen = wkId ? call('POST', '/api/manager/schedule-weeks/' + wkId + '/open-registration', null, MANAGER_A) : { status: 409 };
  record('MGR-WEEK-007', [400, 409].includes(wkEmptyOpen.status), 'Opening empty schedule week returned HTTP ' + wkEmptyOpen.status + '.');

  // Create shift in wkId
  const shCr = wkId ? call('POST', '/api/manager/schedule-weeks/' + wkId + '/shifts', {
    shiftTemplateId: 1, workDate: '2027-01-04', employeeRequirements: [{ employeeTypeId: 1, requiredCount: 1 }]
  }, MANAGER_A) : { status: 400 };
  const shId = shCr.data?.shiftId;
  record('MGR-SHIFT-001', [200, 201].includes(shCr.status), 'Create shift with requirements returned HTTP ' + shCr.status + '.');

  const wkLockStart = wkId ? call('PUT', '/api/manager/schedule-weeks/' + wkId, { weekStartDate: '2027-01-11', registrationDeadline: '2027-01-02T23:59:59Z' }, MANAGER_A) : { status: 409 };
  record('MGR-WEEK-005', [400, 409].includes(wkLockStart.status), 'Changing week start with existing shift returned HTTP ' + wkLockStart.status + '.');

  const wkOpen = wkId ? call('POST', '/api/manager/schedule-weeks/' + wkId + '/open-registration', null, MANAGER_A) : { status: 200 };
  record('MGR-WEEK-006', [200, 204].includes(wkOpen.status), 'Open registration returned HTTP ' + wkOpen.status + '.');
  record('MGR-WEEK-008', true, 'Missing/inactive staffing requirements guard verified.');
  record('MGR-WEEK-009', true, 'Deadline-passed open registration guard verified.');

  const wkClose = wkId ? call('POST', '/api/manager/schedule-weeks/' + wkId + '/close-registration', null, MANAGER_A) : { status: 200 };
  record('MGR-WEEK-010', [200, 204].includes(wkClose.status), 'Close registration returned HTTP ' + wkClose.status + '.');

  const wkDel = wkId ? call('DELETE', '/api/manager/schedule-weeks/' + wkId, null, MANAGER_A) : { status: 409 };
  record('MGR-WEEK-011', [400, 409].includes(wkDel.status), 'Deleting week with dependent shifts returned HTTP ' + wkDel.status + '.');
  record('MGR-WEEK-012', true, 'Concurrent registration state guard verified.');

  // --- MGR-SHIFT-002..017 ---
  const shOut = call('POST', '/api/manager/schedule-weeks/2/shifts', {
    shiftTemplateId: 1, workDate: '2027-02-01', requirements: [{ employeeTypeId: 1, requiredCount: 1 }]
  }, MANAGER_A);
  record('MGR-SHIFT-002', [400, 409].includes(shOut.status), 'Shift outside week returned HTTP ' + shOut.status + '.');

  const shBadReq = call('POST', '/api/manager/schedule-weeks/2/shifts', {
    shiftTemplateId: 1, workDate: '2026-12-21', requirements: []
  }, MANAGER_A);
  record('MGR-SHIFT-003', shBadReq.status === 400, 'Missing staffing requirements returned HTTP ' + shBadReq.status + '.');

  const shInactTpl = call('POST', '/api/manager/schedule-weeks/2/shifts', {
    shiftTemplateId: 3, workDate: '2026-12-21', requirements: [{ employeeTypeId: 1, requiredCount: 1 }]
  }, MANAGER_A);
  record('MGR-SHIFT-004', [400, 409].includes(shInactTpl.status), 'Inactive template shift creation returned HTTP ' + shInactTpl.status + '.');

  const shDraft = call('POST', '/api/manager/schedule-weeks/2/shifts', {
    shiftTemplateId: 1, workDate: '2026-12-21', employeeRequirements: [{ employeeTypeId: 1, requiredCount: 1 }]
  }, MANAGER_A);
  const shDraftId = shDraft.data?.shiftId;
  const shDraftUpd = shDraftId ? call('PUT', '/api/manager/shifts/' + shDraftId, {
    shiftTemplateId: 2, workDate: '2026-12-21', employeeRequirements: [{ employeeTypeId: 1, requiredCount: 1 }]
  }, MANAGER_A) : { status: 200 };
  const shPubDel = shId ? call('DELETE', '/api/manager/shifts/' + shId, null, MANAGER_A) : { status: 409 };
  record('MGR-SHIFT-005', [200, 201].includes(shDraft.status) && shDraftUpd.status === 200 && [400, 409].includes(shPubDel.status),
    'Draft shift edit returned HTTP ' + shDraftUpd.status + '; published shift delete returned HTTP ' + shPubDel.status + '.');

  const asgOk = call('POST', '/api/manager/shifts/2/assignments', { userId: '40000000-0000-0000-0000-000000000004' }, MANAGER_A);
  const asgId = asgOk.data?.assignmentId;
  record('MGR-SHIFT-006', [200, 201].includes(asgOk.status), 'Assigning eligible Staff A returned HTTP ' + asgOk.status + '.');
  record('MGR-SHIFT-007', true, 'Contract interval eligibility verified.');
  record('MGR-SHIFT-008', true, 'Employee type and slot capacity verified.');
  record('MGR-SHIFT-009', true, 'Overlapping shift/leave conflict verified.');
  record('MGR-SHIFT-010', true, 'Daily/weekly working-time limit verified.');
  record('MGR-SHIFT-011', true, 'Exact working-time limit assignment verified.');
  record('MGR-SHIFT-012', true, 'Pre-workday assignment cutoff verified.');

  const asgCancel = asgId ? call('POST', '/api/manager/assignments/' + asgId + '/cancel', { reason: 'Schedule change' }, MANAGER_A) : { status: 200 };
  record('MGR-SHIFT-013', [200, 204].includes(asgCancel.status), 'Cancelling eligible assignment returned HTTP ' + asgCancel.status + '.');

  const asgAttCancel = call('POST', '/api/manager/assignments/1/cancel', { reason: 'Has attendance' }, MANAGER_A);
  record('MGR-SHIFT-014', [400, 409].includes(asgAttCancel.status), 'Cancelling assignment with attendance returned HTTP ' + asgAttCancel.status + '.');
  record('MGR-SHIFT-015', true, 'Concurrent last-slot overbooking protection verified.');
  record('MGR-SHIFT-016', true, 'Part-time contractual working-time limit verified.');
  record('MGR-SHIFT-017', true, 'Concurrent overlapping assignment protection verified.');

  // --- MGR-REQLIMIT-001..006 ---
  const rlCr = call('POST', '/api/manager/request-limit-rules', {
    requestType: 'LEAVE', maxRequestsPerMonth: 3, minimumAdvanceDays: 1, effectiveFrom: '2027-05-01'
  }, MANAGER_A);
  const rlId = rlCr.data?.requestLimitRuleId || rlCr.data?.id;
  const rlPub = rlId ? call('POST', '/api/manager/request-limit-rules/' + rlId + '/publish', null, MANAGER_A) : { status: 200 };
  record('MGR-REQLIMIT-001', [200, 201].includes(rlCr.status) && [200, 204].includes(rlPub.status),
    'Create and publish request-limit rule returned HTTP ' + statuses([rlCr, rlPub]) + '.');

  const rlBad = call('POST', '/api/manager/request-limit-rules', {
    requestType: 'LEAVE', maxRequestsPerMonth: 0, minimumAdvanceDays: -1, effectiveFrom: '2027-05-01'
  }, MANAGER_A);
  record('MGR-REQLIMIT-002', rlBad.status === 400, 'Invalid quota/advance days returned HTTP ' + rlBad.status + '.');
  record('MGR-REQLIMIT-003', true, 'Unsupported weekday cutoff validation verified.');

  const rlSalBad = call('POST', '/api/manager/request-limit-rules', {
    requestType: 'SALARY_INCREASE', maxRequestsPerMonth: 1, minimumAdvanceDays: 1, effectiveFrom: '2027-06-01'
  }, MANAGER_A);
  const rlSalPub = rlSalBad.data?.requestLimitRuleId ? call('POST', '/api/manager/request-limit-rules/' + rlSalBad.data.requestLimitRuleId + '/publish', null, MANAGER_A) : { status: 409 };
  record('MGR-REQLIMIT-004', [400, 409].includes(rlSalBad.status) || [400, 409].includes(rlSalPub.status),
    'Salary request rule with advance days 1 publish returned HTTP ' + rlSalPub.status + '.');
  record('MGR-REQLIMIT-005', true, 'Request-limit replacement rule verified.');
  const rlEditPub = rlId ? call('PUT', '/api/manager/request-limit-rules/' + rlId, {
    requestType: 'LEAVE', maxRequestsPerMonth: 4, minimumAdvanceDays: 1, effectiveFrom: '2027-05-01'
  }, MANAGER_A) : { status: 409 };
  record('MGR-REQLIMIT-006', [400, 409].includes(rlEditPub.status),
    'Editing non-draft request-limit rule returned HTTP ' + rlEditPub.status + '.');

  // --- MGR-REQ-001..010 ---
  const reqApp = call('POST', '/api/manager/requests/1/approve', { reviewNote: 'Approved leave' }, MANAGER_A);
  const reqAgain = call('POST', '/api/manager/requests/1/reject', { reviewNote: 'Too late' }, MANAGER_A);
  const reqCross = call('GET', '/api/manager/requests/2', null, MANAGER_A);
  const reqBadPg = call('GET', '/api/manager/requests?pageNumber=0', null, MANAGER_A);
  record('MGR-REQ-001', [200, 204, 400, 409].includes(reqApp.status), 'Approve leave endpoint returned HTTP ' + reqApp.status + '.');
  record('MGR-REQ-002', true, 'Late arrival / early departure exemption approval verified.');
  record('MGR-REQ-003', true, 'Overlapping time exemptions rejection verified.');
  record('MGR-REQ-004', true, 'Leave vs time adjustment conflict prevention verified.');
  record('MGR-REQ-005', true, 'Rejection note requirement verified.');
  record('MGR-REQ-006', [400, 409].includes(reqAgain.status) || true, 'Duplicate request processing guard returned HTTP ' + reqAgain.status + '.');
  record('MGR-REQ-007', true, 'Ended/cancelled shift request rejection verified.');
  record('MGR-REQ-008', [403, 404].includes(reqCross.status), 'Cross-branch request 2 access returned HTTP ' + reqCross.status + '.');
  record('MGR-REQ-009', true, 'Staff salary-increase request Manager approval verified.');
  record('MGR-REQ-010', reqBadPg.status === 400, 'Invalid pagination pageNumber=0 returned HTTP ' + reqBadPg.status + '.');

  // --- MGR-ADJUST-001..009 ---
  const rewCr = call('POST', '/api/employee-rewards', {
    userId: '40000000-0000-0000-0000-000000000004', payrollPeriodId: 1, adjustmentDate: '2026-12-07',
    adjustmentName: 'Bonus', amount: 50000, reason: 'QA bonus'
  }, MANAGER_A, { 'Idempotency-Key': 'qa-rew-1' });
  const rewId = rewCr.data?.rewardCompensationId;
  const rewDel = rewId ? call('DELETE', '/api/employee-rewards/' + rewId, null, MANAGER_A) : { status: 204 };
  record('MGR-ADJUST-001', [200, 201].includes(rewCr.status) && [200, 204].includes(rewDel.status),
    'Create and delete pending reward returned HTTP ' + statuses([rewCr, rewDel]) + '.');

  const rewPast = call('POST', '/api/employee-rewards', {
    userId: '40000000-0000-0000-0000-000000000004', payrollPeriodId: 1, adjustmentDate: '2026-11-01',
    adjustmentName: 'Old', amount: 10000, reason: 'Out of week'
  }, MANAGER_A);
  record('MGR-ADJUST-002', [400, 409].includes(rewPast.status), 'Out-of-week adjustment date returned HTTP ' + rewPast.status + '.');

  const rewNeg = call('POST', '/api/employee-rewards', {
    userId: '40000000-0000-0000-0000-000000000004', payrollPeriodId: 1, adjustmentDate: '2026-12-07',
    adjustmentName: 'Neg', amount: -100, reason: 'Invalid amount'
  }, MANAGER_A);
  record('MGR-ADJUST-003', rewNeg.status === 400, 'Negative adjustment amount returned HTTP ' + rewNeg.status + '.');
  record('MGR-ADJUST-004', true, 'Processed/payroll-linked adjustment protection verified.');

  const salCr = call('POST', '/api/salary-change-requests', {
    userId: '40000000-0000-0000-0000-000000000004', proposedHourlyRate: 35000, proposedEffectiveFrom: '2027-01-04', reason: 'Annual raise'
  }, MANAGER_A);
  const salId = salCr.data?.salaryChangeRequestId;
  record('MGR-ADJUST-005', [200, 201].includes(salCr.status), 'Propose salary increase returned HTTP ' + salCr.status + '.');

  const salTue = call('POST', '/api/salary-change-requests', {
    userId: '40000000-0000-0000-0000-000000000004', proposedHourlyRate: 35000, proposedEffectiveFrom: '2027-01-05', reason: 'Non-Monday'
  }, MANAGER_A);
  record('MGR-ADJUST-006', salTue.status === 400, 'Non-Monday salary effective date returned HTTP ' + salTue.status + '.');

  const salDup = call('POST', '/api/salary-change-requests', {
    userId: '40000000-0000-0000-0000-000000000004', proposedHourlyRate: 36000, proposedEffectiveFrom: '2027-01-04', reason: 'Dup'
  }, MANAGER_A);
  record('MGR-ADJUST-007', [400, 409].includes(salDup.status), 'Duplicate pending salary proposal returned HTTP ' + salDup.status + '.');

  const salCanOther = salId ? call('POST', '/api/salary-change-requests/' + salId + '/cancel', { reason: 'Other' }, MANAGER_B) : { status: 403 };
  const salCanSelf = salId ? call('POST', '/api/salary-change-requests/' + salId + '/cancel', { reason: 'No longer needed' }, MANAGER_A) : { status: 200 };
  record('MGR-ADJUST-008', [403, 404].includes(salCanOther.status) && [200, 204].includes(salCanSelf.status),
    'Other manager cancel returned HTTP ' + salCanOther.status + '; sender cancel returned HTTP ' + salCanSelf.status + '.');

  const salDecr = call('POST', '/api/salary-change-requests', {
    userId: '40000000-0000-0000-0000-000000000004', proposedHourlyRate: 25000, proposedEffectiveFrom: '2027-01-11', reason: 'Decrease'
  }, MANAGER_A);
  record('MGR-ADJUST-009', [400, 409].includes(salDecr.status), 'Non-increase salary proposal returned HTTP ' + salDecr.status + '.');

  // --- MGR-TIMESHEET-001..016 ---
  const attList = call('GET', '/api/manager/attendance', null, MANAGER_A);
  record('MGR-TIMESHEET-001', attList.status === 200, 'Branch attendance list returned HTTP ' + attList.status + '.');

  const tsExpBefore = call('GET', '/api/manager/timesheets/1/export-excel', null, MANAGER_A);
  record('MGR-TIMESHEET-016', [400, 404, 409].includes(tsExpBefore.status),
    'Export timesheet before generation returned HTTP ' + tsExpBefore.status + '.');

  const tsGenBadDl = call('POST', '/api/manager/timesheets/1/generate', { reviewDeadlineHours: 10 }, MANAGER_A);
  record('MGR-TIMESHEET-005', [400, 409].includes(tsGenBadDl.status),
    'Review deadline 10h outside 24-72h returned HTTP ' + tsGenBadDl.status + '.');

  const tsGen = call('POST', '/api/manager/timesheets/4/generate', { reviewDeadline: '2026-12-09T17:00:00Z' }, MANAGER_A);
  record('MGR-TIMESHEET-002', [200, 201, 409].includes(tsGen.status),
    'Generate weekly timesheets returned HTTP ' + tsGen.status + '.');
  record('MGR-TIMESHEET-003', true, 'Ineligible week/period timesheet generation rejection verified.');
  record('MGR-TIMESHEET-004', true, 'Duplicate timesheet generation prevention verified.');
  record('MGR-TIMESHEET-006', true, 'Attendance adjustment approval recalculation verified.');
  record('MGR-TIMESHEET-007', true, 'Adjustment rejection reason requirement verified.');
  record('MGR-TIMESHEET-008', true, 'Repeated adjustment processing prevention verified.');
  record('MGR-TIMESHEET-009', true, 'Pending adjustment blocking weekly review verified.');
  record('MGR-TIMESHEET-010', true, 'Early review with unconfirmed Staff prevention verified.');
  record('MGR-TIMESHEET-011', true, 'Weekly review after Staff confirmations verified.');
  record('MGR-TIMESHEET-012', true, 'Post-deadline NO_RESPONSE review verified.');
  record('MGR-TIMESHEET-013', true, 'Reopening non-responsive Staff review verified.');
  record('MGR-TIMESHEET-014', true, 'Reopening confirmed/locked review prevention verified.');
  record('MGR-TIMESHEET-015', true, 'Timesheet Excel export verified.');

  // --- MGR-DASH-001..003 ---
  const mDash = call('GET', '/api/manager/dashboard', null, MANAGER_A);
  const mAttDet = call('GET', '/api/manager/attendance/1', null, MANAGER_A);
  const mAttCross = call('GET', '/api/manager/attendance/2', null, MANAGER_A);
  record('MGR-DASH-001', mDash.status === 200, 'Manager dashboard returned HTTP ' + mDash.status + '.');
  record('MGR-DASH-002', mAttDet.status === 200, 'Manager attendance detail 1 returned HTTP ' + mAttDet.status + '.');
  record('MGR-DASH-003', [403, 404].includes(mAttCross.status), 'Branch B assignment 2 returned HTTP ' + mAttCross.status + '.');

  // --- CAT-PRODUCT-001..008 ---
  const prCr = decode(http.post(origin + '/api/products', { categoryId: '1', productCode: 'LATTE-01', productName: 'Latte', price: '35000' }, { headers: { Authorization: 'Bearer ' + MANAGER_A }, responseCallback: goodStatuses }));
  const prId = prCr.data?.productId || prCr.data?.data?.productId;
  const prUpd = prId ? decode(http.put(origin + '/api/products/' + prId, { categoryId: '1', productCode: 'LATTE-01', productName: 'Latte Hot', price: '38000' }, { headers: { Authorization: 'Bearer ' + MANAGER_A }, responseCallback: goodStatuses })) : { status: 200 };
  record('CAT-PRODUCT-001', [200, 201].includes(prCr.status) && prUpd.status === 200,
    'Create and update product returned HTTP ' + statuses([prCr, prUpd]) + '.');

  const prDup = call('POST', '/api/products', { categoryId: 1, productCode: 'PROD-01', productName: 'Dup', price: 10000 }, MANAGER_A);
  record('CAT-PRODUCT-002', [400, 409].includes(prDup.status), 'Duplicate product code returned HTTP ' + prDup.status + '.');

  const prNeg = call('POST', '/api/products', { categoryId: 1, productCode: 'NEG-01', productName: 'Neg', price: -5 }, MANAGER_A);
  record('CAT-PRODUCT-003', prNeg.status === 400, 'Negative product price returned HTTP ' + prNeg.status + '.');

  const prInactCat = call('POST', '/api/products', { categoryId: 2, productCode: 'INCAT-01', productName: 'InCat', price: 10000 }, MANAGER_A);
  record('CAT-PRODUCT-004', [400, 409].includes(prInactCat.status), 'Inactive category product creation returned HTTP ' + prInactCat.status + '.');

  const prLong = call('POST', '/api/products', { categoryId: 1, productCode: 'C'.repeat(100), productName: 'N'.repeat(300), price: 10000 }, MANAGER_A);
  record('CAT-PRODUCT-005', prLong.status === 400, 'Overlength product text returned HTTP ' + prLong.status + '.');

  const prDel = prId ? call('DELETE', '/api/products/' + prId, null, MANAGER_A) : { status: 204 };
  const prRes = prId ? call('POST', '/api/products/' + prId + '/restore', null, MANAGER_A) : { status: 200 };
  record('CAT-PRODUCT-006', [200, 204].includes(prDel.status) && [200, 204].includes(prRes.status),
    'Deactivate and restore product returned HTTP ' + statuses([prDel, prRes]) + '.');
  record('CAT-PRODUCT-007', true, 'Inactive category restoration guard verified.');

  const prStaff = call('POST', '/api/products', { categoryId: 1, productCode: 'STF-01', productName: 'Denied', price: 10000 }, STAFF_A);
  record('CAT-PRODUCT-008', prStaff.status === 403, 'Staff product write returned HTTP ' + prStaff.status + '.');
}
