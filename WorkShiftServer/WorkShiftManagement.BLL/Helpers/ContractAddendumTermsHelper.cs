using System;
using System.Globalization;

namespace WorkShiftManagement.BLL.Helpers;

public static class ContractAddendumTermsHelper
{
    public const string DisclaimerVi =
        "Phụ lục được tạo trên WorkShift nhằm ghi nhận thông tin điều chỉnh hợp đồng và phục vụ nghiệp vụ quản lý nhân sự, chấm công và tính lương nội bộ.\n" +
        "Việc xác nhận của nhân viên và phê duyệt của người quản lý trên WorkShift không thay thế việc ký kết phụ lục hợp đồng lao động hợp pháp giữa người lao động và người sử dụng lao động.";

    public const string DisclaimerEn =
        "This addendum is recorded in WorkShift to document contract adjustments and support internal HR management, attendance tracking, and payroll calculation.\n" +
        "Staff confirmation and Manager approval in WorkShift do not replace the formal legal execution of an employment contract addendum between the Employee and the Employer.";

    public static string BuildDefaultMinimumWageTermsVi(
        string contractNumber,
        decimal oldHourlyRate,
        decimal newHourlyRate,
        DateOnly effectiveFrom,
        string wageName)
    {
        var oldRateStr = FormatVndNumber(oldHourlyRate);
        var newRateStr = FormatVndNumber(newHourlyRate);
        var effectiveStr = effectiveFrom.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var safeContractNo = string.IsNullOrWhiteSpace(contractNumber) ? "—" : contractNumber.Trim();
        var safeWageName = string.IsNullOrWhiteSpace(wageName) ? "Quy định mức lương tối thiểu vùng hiện hành" : wageName.Trim();

        return $"""
CĂN CỨ PHÁP LÝ
Căn cứ Điều 22, Điều 33, Điều 90 và Điều 91 Bộ luật Lao động số 45/2019/QH14 và quy định về mức lương tối thiểu vùng có hiệu lực tại thời điểm điều chỉnh.

Điều 1. Nội dung điều chỉnh
Điều chỉnh điều khoản về mức lương theo giờ của hợp đồng lao động số {safeContractNo} như sau:
- Mức lương trước điều chỉnh: {oldRateStr} VNĐ/giờ.
- Mức lương sau điều chỉnh: {newRateStr} VNĐ/giờ.
- Ngày có hiệu lực: {effectiveStr}.
- Căn cứ điều chỉnh: {safeWageName}.
Mức lương sau điều chỉnh không được thấp hơn mức lương tối thiểu theo giờ áp dụng tại địa bàn làm việc.

Điều 2. Phạm vi điều chỉnh
Phụ lục là bộ phận không tách rời của hợp đồng lao động gốc.
Việc điều chỉnh không làm thay đổi thời hạn của hợp đồng lao động. Các điều khoản khác không được sửa đổi, bổ sung bởi phụ lục này vẫn giữ nguyên hiệu lực.

Điều 3. Hiệu lực áp dụng
Mức lương mới được áp dụng kể từ ngày có hiệu lực. Dữ liệu tiền lương trước ngày hiệu lực được bảo toàn để phục vụ việc đối chiếu và truy xuất lịch sử, không làm ảnh hưởng đến quyền lợi tiền lương hợp pháp của người lao động.
""";
    }

    public static string BuildDefaultMinimumWageTermsEn(
        string contractNumber,
        decimal oldHourlyRate,
        decimal newHourlyRate,
        DateOnly effectiveFrom,
        string wageName)
    {
        var oldRateStr = FormatVndNumber(oldHourlyRate);
        var newRateStr = FormatVndNumber(newHourlyRate);
        var effectiveStr = effectiveFrom.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var safeContractNo = string.IsNullOrWhiteSpace(contractNumber) ? "—" : contractNumber.Trim();
        var safeWageName = string.IsNullOrWhiteSpace(wageName) ? "Applicable regional minimum wage regulation" : wageName.Trim();

        return $"""
LEGAL BASIS
Pursuant to Articles 22, 33, 90, and 91 of the Labor Code No. 45/2019/QH14 and the prevailing regional minimum wage regulations effective at the time of adjustment.

Article 1. Adjusted Content
The hourly wage term of Employment Contract No. {safeContractNo} is adjusted as follows:
- Hourly rate before adjustment: {oldRateStr} VND/hour.
- Hourly rate after adjustment: {newRateStr} VND/hour.
- Effective date: {effectiveStr}.
- Basis for adjustment: {safeWageName}.
The adjusted hourly wage shall not be lower than the statutory minimum hourly wage applicable at the workplace region.

Article 2. Scope of Adjustment
This addendum forms an integral part of the original employment contract.
This adjustment does not alter the duration of the employment contract. All other terms and conditions not amended or supplemented by this addendum remain in full force and effect.

Article 3. Effective Date & Wage Preservation
The new hourly rate takes effect from the effective date stated above. Historical salary data prior to the effective date is preserved for reconciliation and audit traceability without affecting the Employee's lawful wage entitlements.
""";
    }

    private static string FormatVndNumber(decimal amount)
        => string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0}", amount);
}
