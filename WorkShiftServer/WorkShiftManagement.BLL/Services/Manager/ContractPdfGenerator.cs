using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WorkShiftManagement.BLL.Helpers;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.BLL.Services.Manager;

public class ContractPdfGenerator : IContractPdfGenerator
{
    private const string DisclaimerVi =
        "Thông tin hợp đồng này được ghi nhận trên WorkShift nhằm phục vụ quản lý lịch làm việc, chấm công và tính lương. Việc xác nhận của người lao động và phê duyệt của người quản lý là các thao tác quản lý nghiệp vụ nội bộ, không thay thế việc giao kết hợp đồng lao động chính thức bên ngoài hệ thống.";

    private const string DisclaimerEn =
        "This employment contract record is maintained in WorkShift for workforce scheduling, attendance tracking, and payroll calculation. Staff confirmation and Manager approval are internal workflow actions and do not replace the formal execution of an employment contract outside the system.";

    static ContractPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(EmploymentContract contract, bool isPreview, bool isReconstructedReference = false)
    {
        var isVietnamese = IsVietnameseDocument(contract);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(10.5f).FontFamily(Fonts.Arial));

                page.Header().Element(c => ComposeHeader(c, isVietnamese));
                page.Content().Element(c => ComposeContent(c, contract, isPreview, isReconstructedReference, isVietnamese));
                page.Footer().Element(c => ComposeFooter(c, contract, isVietnamese));
            });
        });

        return document.GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, bool isVietnamese)
    {
        container.Column(col =>
        {
            col.Item().Text(isVietnamese ? "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM" : "SOCIALIST REPUBLIC OF VIETNAM")
                .Bold().FontSize(11.5f).AlignCenter();
            col.Item().Text(isVietnamese ? "Độc lập - Tự do - Hạnh phúc" : "Independence - Freedom - Happiness")
                .Bold().FontSize(10.5f).AlignCenter();
            col.Item().PaddingTop(4).PaddingBottom(6).LineHorizontal(1).LineColor(Colors.Grey.Medium);
        });
    }

    private static void ComposeContent(
        IContainer container,
        EmploymentContract contract,
        bool isPreview,
        bool isReconstructedReference,
        bool isVietnamese)
    {
        container.PaddingVertical(6).Column(col =>
        {
            if (isPreview)
            {
                col.Item().PaddingBottom(10).Background(Colors.Amber.Lighten4).Padding(8).Text(
                        isVietnamese
                            ? "--- BẢN XEM TRƯỚC (DRAFT) - CHỈ DÙNG ĐỂ THAM KHẢO NỘI BỘ ---"
                            : "--- DRAFT PREVIEW - INTERNAL REFERENCE ONLY ---")
                    .Bold().FontSize(10.5f).FontColor(Colors.Amber.Darken3).AlignCenter();
            }
            else if (isReconstructedReference)
            {
                col.Item().PaddingBottom(10).Background(Colors.Blue.Lighten5).Border(1).BorderColor(Colors.Blue.Lighten2).Padding(8).Text(
                        isVietnamese
                            ? "BẢN THAM CHIẾU ĐƯỢC DỰNG LẠI TỪ DỮ LIỆU ĐÃ LƯU TRÊN HỆ THỐNG (KHÔNG PHẢI TỆP PHÁT HÀNH GỐC)"
                            : "RECONSTRUCTED REFERENCE COPY GENERATED FROM STORED RECORD DATA (NOT THE ORIGINAL ISSUED FILE)")
                    .Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3).AlignCenter();
            }

            col.Item().Text(isVietnamese ? "HỢP ĐỒNG LAO ĐỘNG" : "EMPLOYMENT CONTRACT")
                .Bold().FontSize(17).FontColor(Colors.Indigo.Darken3).AlignCenter();
            col.Item().Text(
                    isVietnamese
                        ? $"Số hợp đồng: {contract.ContractNumber}"
                        : $"Contract No.: {contract.ContractNumber}")
                .FontSize(10).FontColor(Colors.Grey.Darken1).AlignCenter();

            // 1. Thông tin đơn vị làm việc
            col.Item().PaddingTop(14).Text(isVietnamese ? "1. THÔNG TIN ĐƠN VỊ LÀM VIỆC" : "1. WORKPLACE INFORMATION")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(170);
                    cols.RelativeColumn();
                });

                AddTableRow(table, isVietnamese ? "Chi nhánh:" : "Branch:", SafeValue(contract.BranchNameSnapshot));
                AddTableRow(table, isVietnamese ? "Địa chỉ chi nhánh:" : "Branch Address:", SafeValue(contract.BranchAddressSnapshot));
                AddTableRow(table, isVietnamese ? "Khu vực áp dụng:" : "Applicable Region:", SafeValue(contract.RegionNameSnapshot));
            });

            // 2. Thông tin người lao động
            col.Item().PaddingTop(12).Text(isVietnamese ? "2. THÔNG TIN NGƯỜI LAO ĐỘNG" : "2. EMPLOYEE INFORMATION")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(170);
                    cols.RelativeColumn();
                });

                var empDisplayName = !string.IsNullOrWhiteSpace(contract.EmployeeFullNameSnapshot)
                    ? contract.EmployeeFullNameSnapshot
                    : (!string.IsNullOrWhiteSpace(contract.User?.FullName) ? contract.User.FullName : "—");
                AddTableRow(table, isVietnamese ? "Họ và tên:" : "Full Name:", empDisplayName);
                AddTableRow(table, isVietnamese ? "Số điện thoại:" : "Phone Number:", SafeValue(contract.EmployeePhoneSnapshot));
                AddTableRow(table, isVietnamese ? "Số CCCD / CMND:" : "National ID / CCCD:", SafeValue(contract.EmployeeIdentityNoSnapshot));
                AddTableRow(table, isVietnamese ? "Địa chỉ thường trú:" : "Permanent Address:", SafeValue(contract.EmployeeAddressSnapshot));
                AddTableRow(table, isVietnamese ? "Vị trí / Chức danh:" : "Position / Title:", SafeValue(contract.EmployeePositionSnapshot));
            });

            // 3. Thông tin hợp đồng
            col.Item().PaddingTop(12).Text(isVietnamese ? "3. THÔNG TIN HỢP ĐỒNG" : "3. CONTRACT INFORMATION")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(170);
                    cols.RelativeColumn();
                });

                AddTableRow(table, isVietnamese ? "Số hợp đồng:" : "Contract Number:", contract.ContractNumber);
                AddTableRow(
                    table,
                    isVietnamese ? "Hình thức làm việc:" : "Employment Type:",
                    isVietnamese ? "Không trọn thời gian (Part-time)" : "Part-time");
                AddTableRow(
                    table,
                    isVietnamese ? "Ngày bắt đầu:" : "Start Date:",
                    contract.StartDate.ToString("dd/MM/yyyy"));
                AddTableRow(
                    table,
                    isVietnamese ? "Ngày kết thúc:" : "End Date:",
                    contract.EndDate.HasValue
                        ? contract.EndDate.Value.ToString("dd/MM/yyyy")
                        : (isVietnamese ? "Không xác định thời hạn" : "Indefinite"));
                AddTableRow(
                    table,
                    isVietnamese ? "Mức lương theo giờ:" : "Hourly Rate:",
                    isVietnamese
                        ? $"{contract.HourlyRate:N0} VND/giờ"
                        : $"{contract.HourlyRate:N0} VND/hour");
                AddTableRow(
                    table,
                    isVietnamese ? "Thời gian làm tối đa/ngày:" : "Maximum Daily Working Hours:",
                    FormatWorkingLimitDisplay(contract.MaxDailyWorkingMinutes, isWeekly: false, isVietnamese));
                AddTableRow(
                    table,
                    isVietnamese ? "Thời gian làm tối đa/tuần:" : "Maximum Weekly Working Hours:",
                    FormatWorkingLimitDisplay(contract.MaxWeeklyWorkingMinutes, isWeekly: true, isVietnamese));
            });

            // 4. Điều khoản lao động
            col.Item().PaddingTop(12).Text(isVietnamese ? "4. ĐIỀU KHOẢN LAO ĐỘNG" : "4. EMPLOYMENT CONTRACT TERMS")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);

            if (!string.IsNullOrWhiteSpace(contract.ContractTerms))
            {
                col.Item().PaddingTop(5).Background(Colors.Grey.Lighten4).Padding(10).Column(termsCol =>
                {
                    var lines = contract.ContractTerms.Replace("\r\n", "\n").Split('\n');
                    foreach (var rawLine in lines)
                    {
                        var trimmed = rawLine.Trim();
                        if (string.IsNullOrEmpty(trimmed))
                        {
                            termsCol.Item().PaddingTop(4);
                            continue;
                        }

                        var isSectionHeading = IsTermsHeadingLine(trimmed);
                        var item = termsCol.Item().PaddingTop(isSectionHeading ? 5 : 2).Text(trimmed).FontSize(9.5f);
                        if (isSectionHeading)
                        {
                            item.Bold().FontColor(Colors.Indigo.Darken3);
                        }
                        else
                        {
                            item.LineHeight(1.3f).FontColor(Colors.Grey.Darken4);
                        }
                    }
                });
            }
            else
            {
                col.Item().PaddingTop(5).Text(isVietnamese ? "Không có điều khoản bổ sung." : "No additional terms specified.")
                    .FontSize(9.5f).Italic().FontColor(Colors.Grey.Darken1);
            }

            // 5. Xác nhận thông tin trên WorkShift (ShowEntire prevents boxes splitting across pages)
            col.Item().PaddingTop(16).ShowEntire().Column(confirmSection =>
            {
                confirmSection.Item().Text(
                        isVietnamese
                            ? "5. XÁC NHẬN THÔNG TIN TRÊN WORKSHIFT"
                            : "5. INTERNAL CONFIRMATION ON WORKSHIFT")
                    .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);

                confirmSection.Item().PaddingTop(4).Background(Colors.Grey.Lighten4).Border(0.75f).BorderColor(Colors.Grey.Lighten1).Padding(8)
                    .Text(isVietnamese ? DisclaimerVi : DisclaimerEn)
                    .FontSize(8.5f).Italic().LineHeight(1.3f).FontColor(Colors.Grey.Darken3);

                confirmSection.Item().PaddingTop(10).Row(row =>
                {
                    // Cột trái: Xác nhận của người lao động
                    row.RelativeItem().PaddingRight(10).Column(empCol =>
                    {
                        empCol.Item().Text(isVietnamese ? "NGƯỜI LAO ĐỘNG XÁC NHẬN" : "STAFF CONFIRMATION")
                            .Bold().FontSize(10).FontColor(Colors.Indigo.Darken3).AlignCenter();
                        empCol.Item().Text(isVietnamese ? "(Xác nhận thông tin trên hệ thống)" : "(Internal Confirmation)")
                            .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                        empCol.Item().PaddingTop(6);

                        var empFullName = !string.IsNullOrWhiteSpace(contract.EmployeeFullNameSnapshot)
                            ? contract.EmployeeFullNameSnapshot
                            : (!string.IsNullOrWhiteSpace(contract.User?.FullName) ? contract.User.FullName : "Employee");

                        if (contract.StaffAcceptedAt.HasValue)
                        {
                            var confirmTime = ToVietnamTime(contract.StaffAcceptedAt.Value);
                            empCol.Item().Border(1.25f).BorderColor(Colors.Blue.Darken2).Background(Colors.Blue.Lighten5).Padding(8).Column(box =>
                            {
                                box.Item().Text(isVietnamese ? "✓ ĐÃ XÁC NHẬN BỞI NGƯỜI LAO ĐỘNG" : "✓ CONFIRMED BY STAFF")
                                    .Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3).AlignCenter();
                                box.Item().PaddingTop(4).Text(empFullName).Bold().FontSize(10.5f).FontColor(Colors.Blue.Darken4).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Số CCCD: {SafeValue(contract.EmployeeIdentityNoSnapshot)}"
                                            : $"National ID: {SafeValue(contract.EmployeeIdentityNoSnapshot)}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Thời điểm xác nhận: {confirmTime:dd/MM/yyyy HH:mm:ss}"
                                            : $"Confirmed at: {confirmTime:dd/MM/yyyy HH:mm:ss}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? "Ghi nhận qua tài khoản WorkShift"
                                            : "Recorded via Staff WorkShift account")
                                    .FontSize(7.5f).Italic().FontColor(Colors.Blue.Darken2).AlignCenter();
                            });
                        }
                        else
                        {
                            var pendingText = contract.Status == "ACTIVE"
                                ? (isVietnamese
                                    ? "(Chưa ghi nhận thời điểm xác nhận trên hệ thống)"
                                    : "(Staff confirmation timestamp not recorded)")
                                : (isVietnamese
                                    ? "(Chờ người lao động xác nhận thông tin)"
                                    : "(Pending staff internal confirmation)");

                            empCol.Item().Border(1).BorderColor(Colors.Grey.Medium).Padding(10).Column(box =>
                            {
                                box.Item().PaddingVertical(12).Text(pendingText)
                                    .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                                box.Item().Text(empFullName).Bold().FontSize(9.5f).FontColor(Colors.Grey.Darken3).AlignCenter();
                            });
                        }
                    });

                    // Cột phải: Phê duyệt của quản lý
                    row.RelativeItem().PaddingLeft(10).Column(mgrCol =>
                    {
                        mgrCol.Item().Text(isVietnamese ? "QUẢN LÝ PHÊ DUYỆT" : "MANAGER APPROVAL")
                            .Bold().FontSize(10).FontColor(Colors.Indigo.Darken3).AlignCenter();
                        mgrCol.Item().Text(isVietnamese ? "(Phê duyệt nghiệp vụ nội bộ)" : "(Internal Workflow Approval)")
                            .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                        mgrCol.Item().PaddingTop(6);

                        if (contract.ApprovedAt.HasValue)
                        {
                            var authTime = ToVietnamTime(contract.ApprovedAt.Value);
                            var approvedByName = !string.IsNullOrWhiteSpace(contract.ApprovedByNavigation?.FullName)
                                ? contract.ApprovedByNavigation.FullName
                                : (contract.CreatedByNavigation?.FullName ?? "Manager");

                            mgrCol.Item().Border(1.25f).BorderColor(Colors.Teal.Darken2).Background(Colors.Teal.Lighten5).Padding(8).Column(box =>
                            {
                                box.Item().Text(isVietnamese ? "✓ ĐÃ PHÊ DUYỆT BỞI QUẢN LÝ" : "✓ APPROVED BY MANAGER")
                                    .Bold().FontSize(9.5f).FontColor(Colors.Teal.Darken3).AlignCenter();
                                box.Item().PaddingTop(4).Text(approvedByName).Bold().FontSize(10.5f).FontColor(Colors.Teal.Darken4).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Chi nhánh: {SafeValue(contract.BranchNameSnapshot)}"
                                            : $"Branch: {SafeValue(contract.BranchNameSnapshot)}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Thời điểm phê duyệt: {authTime:dd/MM/yyyy HH:mm:ss}"
                                            : $"Approved at: {authTime:dd/MM/yyyy HH:mm:ss}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? "Phê duyệt quản lý nội bộ trên WorkShift"
                                            : "Internal workflow approval on WorkShift")
                                    .FontSize(7.5f).Italic().FontColor(Colors.Teal.Darken2).AlignCenter();
                            });
                        }
                        else
                        {
                            mgrCol.Item().Border(1).BorderColor(Colors.Grey.Medium).Padding(10).Column(box =>
                            {
                                box.Item().PaddingVertical(12).Text(
                                        isVietnamese
                                            ? "(Chờ quản lý phê duyệt nội bộ)"
                                            : "(Pending manager internal approval)")
                                    .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                                mgrCol.Item().Text(
                                        isVietnamese
                                            ? $"Chi nhánh: {SafeValue(contract.BranchNameSnapshot)}"
                                            : $"Branch: {SafeValue(contract.BranchNameSnapshot)}")
                                    .Bold().FontSize(9.5f).FontColor(Colors.Grey.Darken3).AlignCenter();
                            });
                        }
                    });
                });
            });
        });
    }

    private static void ComposeFooter(IContainer container, EmploymentContract contract, bool isVietnamese)
    {
        container.Row(row =>
        {
            row.RelativeItem().Text(
                    isVietnamese
                        ? $"Số hợp đồng: {contract.ContractNumber}"
                        : $"Contract No.: {contract.ContractNumber}")
                .FontSize(8).FontColor(Colors.Grey.Medium);
            row.RelativeItem().AlignRight().Text(x =>
            {
                x.Span(isVietnamese ? "Trang " : "Page ").FontSize(8).FontColor(Colors.Grey.Medium);
                x.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium);
                x.Span(" / ").FontSize(8).FontColor(Colors.Grey.Medium);
                x.TotalPages().FontSize(8).FontColor(Colors.Grey.Medium);
            });
        });
    }

    private static string FormatWorkingLimitDisplay(int? minutes, bool isWeekly, bool isVietnamese)
    {
        if (!minutes.HasValue)
        {
            return isVietnamese
                ? "Chưa quy định cụ thể (áp dụng theo quy định thời giờ làm việc hiện hành)"
                : "Not specified (subject to applicable working time rule)";
        }

        var hoursText = ContractWorkingTimeHelper.FormatMinutesAsHours(minutes);
        if (isVietnamese)
        {
            return isWeekly ? $"{hoursText} giờ/tuần" : $"{hoursText} giờ/ngày";
        }
        return isWeekly ? $"{hoursText} hours/week" : $"{hoursText} hours/day";
    }

    private static bool IsVietnameseDocument(EmploymentContract contract)
    {
        return ContainsVietnameseChars(contract.ContractTerms);
    }

    private static bool ContainsVietnameseChars(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        const string viChars =
            "ăâđêôơưĂÂĐÊÔƠƯ" +
            "àáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩị" +
            "òóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵ" +
            "ÀÁẢÃẠẰẮẲẴẶẦẤẨẪẬÈÉẺẼẸỀẾỂỄỆÌÍỈĨỊ" +
            "ÒÓỎÕỌỒỐỔỖỘỜỚỞỠỢÙÚỦŨỤỪỨỬỮỰỲÝỶỸỴ";
        foreach (var ch in text)
        {
            if (viChars.IndexOf(ch) >= 0) return true;
        }
        return false;
    }

    private static bool IsTermsHeadingLine(string line)
    {
        if (line.StartsWith("ĐIỀU KHOẢN", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("EMPLOYMENT CONTRACT TERMS", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("TERMS AND CONDITIONS", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Match numbered headings like "1. Thời gian..." or "10. Insurance..."
        var dotIdx = line.IndexOf('.');
        if (dotIdx > 0 && dotIdx <= 3 && int.TryParse(line[..dotIdx], out _))
        {
            return dotIdx + 1 < line.Length && line[dotIdx + 1] == ' ';
        }

        return false;
    }

    private static DateTime ToVietnamTime(DateTime value)
        => (value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc)).AddHours(7);

    private static string SafeValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static void AddTableRow(TableDescriptor table, string label, string value)
    {
        table.Cell().PaddingVertical(2.5f).Text(label).Bold().FontSize(10);
        table.Cell().PaddingVertical(2.5f).Text(value).FontSize(10);
    }
}
