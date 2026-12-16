using System;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WorkShiftManagement.BLL.Helpers;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.BLL.Services.Manager;

public class ContractAddendumPdfGenerator : IContractAddendumPdfGenerator
{
    static ContractAddendumPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(ContractAddendum addendum, EmploymentContract contract, bool isPreview = false)
    {
        var effectiveTerms = ResolveEffectiveTerms(addendum, contract);
        var isVietnamese = IsVietnameseDocument(addendum, contract, effectiveTerms);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10.5f).FontFamily(Fonts.Arial));

                page.Header().Element(c => ComposeHeader(c, isVietnamese));
                page.Content().Element(c => ComposeContent(c, addendum, contract, effectiveTerms, isPreview, isVietnamese));
                page.Footer().Element(c => ComposeFooter(c, addendum, isVietnamese));
            });
        });

        return document.GeneratePdf();
    }

    private static string? ResolveEffectiveTerms(ContractAddendum addendum, EmploymentContract contract)
    {
        if (!string.IsNullOrWhiteSpace(addendum.Terms))
        {
            return addendum.Terms;
        }

        if (string.Equals(addendum.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase)
            && addendum.OldHourlyRate.HasValue
            && addendum.NewHourlyRate.HasValue)
        {
            return ContractAddendumTermsHelper.BuildDefaultMinimumWageTermsVi(
                contract.ContractNumber,
                addendum.OldHourlyRate.Value,
                addendum.NewHourlyRate.Value,
                addendum.EffectiveFrom,
                addendum.RegionalMinimumWage?.WageName ?? string.Empty);
        }

        return null;
    }

    private static void ComposeHeader(IContainer container, bool isVietnamese)
    {
        container.Column(col =>
        {
            col.Item().AlignCenter()
                .Text(isVietnamese ? "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM" : "SOCIALIST REPUBLIC OF VIETNAM")
                .Bold().FontSize(11.5f);
            col.Item().AlignCenter()
                .Text(isVietnamese ? "Độc lập - Tự do - Hạnh phúc" : "Independence - Freedom - Happiness")
                .Bold().FontSize(10.5f);
            col.Item().PaddingTop(4).PaddingBottom(6).LineHorizontal(1).LineColor(Colors.Grey.Medium);
        });
    }

    private static void ComposeContent(
        IContainer container,
        ContractAddendum addendum,
        EmploymentContract contract,
        string? effectiveTerms,
        bool isPreview,
        bool isVietnamese)
    {
        var empFullName = !string.IsNullOrWhiteSpace(contract.EmployeeFullNameSnapshot)
            ? contract.EmployeeFullNameSnapshot
            : (contract.User?.FullName ?? "Employee");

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

            col.Item().Text(isVietnamese ? "PHỤ LỤC HỢP ĐỒNG LAO ĐỘNG" : "EMPLOYMENT CONTRACT ADDENDUM")
                .Bold().FontSize(16.5f).FontColor(Colors.Indigo.Darken3).AlignCenter();
            col.Item().Text(
                    isVietnamese
                        ? $"Số phụ lục: {addendum.AddendumNumber}  |  Hợp đồng gốc số: {contract.ContractNumber}"
                        : $"Addendum No.: {addendum.AddendumNumber}  |  Original Contract No.: {contract.ContractNumber}")
                .FontSize(9.5f).FontColor(Colors.Grey.Darken1).AlignCenter();

            // 1. Thông tin đơn vị sử dụng lao động
            col.Item().PaddingTop(14).Text(isVietnamese ? "1. THÔNG TIN ĐƠN VỊ LÀM VIỆC" : "1. EMPLOYER INFORMATION")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(170); c.RelativeColumn(); });
                AddTableRow(table, isVietnamese ? "Chi nhánh:" : "Branch:", SafeValue(contract.BranchNameSnapshot));
                AddTableRow(table, isVietnamese ? "Địa chỉ chi nhánh:" : "Branch Address:", SafeValue(contract.BranchAddressSnapshot));
                AddTableRow(table, isVietnamese ? "Khu vực áp dụng:" : "Region:", SafeValue(contract.RegionNameSnapshot));
            });

            // 2. Thông tin người lao động
            col.Item().PaddingTop(10).Text(isVietnamese ? "2. THÔNG TIN NGƯỜI LAO ĐỘNG" : "2. EMPLOYEE INFORMATION")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(170); c.RelativeColumn(); });
                AddTableRow(table, isVietnamese ? "Họ và tên:" : "Full Name:", empFullName);
                AddTableRow(table, isVietnamese ? "Số CCCD / CMND:" : "National ID:", SafeValue(contract.EmployeeIdentityNoSnapshot));
                AddTableRow(table, isVietnamese ? "Số điện thoại:" : "Phone:", SafeValue(contract.EmployeePhoneSnapshot));
                AddTableRow(table, isVietnamese ? "Vị trí / Chức danh:" : "Position:", SafeValue(contract.EmployeePositionSnapshot));
            });

            // 3. Nội dung phụ lục
            col.Item().PaddingTop(10).Text(isVietnamese ? "3. THÔNG TIN PHỤ LỤC" : "3. ADDENDUM DETAILS")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(170); c.RelativeColumn(); });
                AddTableRow(table, isVietnamese ? "Loại phụ lục:" : "Addendum Type:", FormatAddendumType(addendum.AddendumType, isVietnamese));
                AddTableRow(table, isVietnamese ? "Hợp đồng gốc:" : "Original Contract:", contract.ContractNumber);
                AddTableRow(table, isVietnamese ? "Ngày có hiệu lực:" : "Effective Date:", addendum.EffectiveFrom.ToString("dd/MM/yyyy"));
                AddTableRow(table, isVietnamese ? "Lý do điều chỉnh:" : "Reason:", SafeValue(addendum.Reason));

                if (string.Equals(addendum.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (addendum.RegionalMinimumWage != null)
                    {
                        AddTableRow(table, isVietnamese ? "Căn cứ điều chỉnh:" : "Minimum Wage Rule:", addendum.RegionalMinimumWage.WageName);
                    }
                    if (addendum.MinimumHourlyRateSnapshot.HasValue)
                    {
                        AddTableRow(
                            table,
                            isVietnamese ? "Lương tối thiểu vùng:" : "Regional Minimum Rate:",
                            isVietnamese
                                ? $"{addendum.MinimumHourlyRateSnapshot.Value:N0} VNĐ/giờ"
                                : $"{addendum.MinimumHourlyRateSnapshot.Value:N0} VND/hour");
                    }
                    if (addendum.OldHourlyRate.HasValue)
                    {
                        AddTableRow(
                            table,
                            isVietnamese ? "Lương trước điều chỉnh:" : "Old Hourly Rate:",
                            isVietnamese
                                ? $"{addendum.OldHourlyRate.Value:N0} VNĐ/giờ"
                                : $"{addendum.OldHourlyRate.Value:N0} VND/hour");
                    }
                    if (addendum.NewHourlyRate.HasValue)
                    {
                        AddTableRow(
                            table,
                            isVietnamese ? "Lương sau điều chỉnh:" : "New Hourly Rate:",
                            isVietnamese
                                ? $"{addendum.NewHourlyRate.Value:N0} VNĐ/giờ"
                                : $"{addendum.NewHourlyRate.Value:N0} VND/hour");
                    }
                }
            });

            // 4. Điều khoản phụ lục
            col.Item().PaddingTop(12).Text(isVietnamese ? "4. ĐIỀU KHOẢN PHỤ LỤC" : "4. SPECIFIC TERMS")
                .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);

            if (!string.IsNullOrWhiteSpace(effectiveTerms))
            {
                col.Item().PaddingTop(5).Background(Colors.Grey.Lighten4).Padding(10).Column(termsCol =>
                {
                    var lines = effectiveTerms.Replace("\r\n", "\n").Split('\n');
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

            var hasInlineDisclaimer = !string.IsNullOrWhiteSpace(effectiveTerms)
                && (effectiveTerms.Contains("LƯU Ý VỀ PHẠM VI SỬ DỤNG", StringComparison.OrdinalIgnoreCase)
                    || effectiveTerms.Contains("SCOPE OF USE", StringComparison.OrdinalIgnoreCase));

            // 5. Xác nhận thông tin trên WorkShift
            col.Item().PaddingTop(16).ShowEntire().Column(confirmSection =>
            {
                confirmSection.Item().Text(
                        isVietnamese
                            ? "5. XÁC NHẬN THÔNG TIN TRÊN WORKSHIFT"
                            : "5. CONFIRMATION & APPROVAL RECORD")
                    .Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);

                if (!hasInlineDisclaimer)
                {
                    confirmSection.Item().PaddingTop(4).Background(Colors.Grey.Lighten4).Border(0.75f).BorderColor(Colors.Grey.Lighten1).Padding(8).Column(dCol =>
                    {
                        dCol.Item().Text(isVietnamese ? "LƯU Ý VỀ PHẠM VI SỬ DỤNG" : "SCOPE OF USE NOTICE")
                            .Bold().FontSize(8.5f).FontColor(Colors.Indigo.Darken3);
                        dCol.Item().PaddingTop(2)
                            .Text(isVietnamese ? ContractAddendumTermsHelper.DisclaimerVi : ContractAddendumTermsHelper.DisclaimerEn)
                            .FontSize(8.5f).Italic().LineHeight(1.3f).FontColor(Colors.Grey.Darken3);
                    });
                }

                confirmSection.Item().PaddingTop(10).Row(row =>
                {
                    row.RelativeItem().PaddingRight(12).Column(empCol =>
                    {
                        empCol.Item().Text(isVietnamese ? "NGƯỜI LAO ĐỘNG XÁC NHẬN" : "EMPLOYEE CONFIRMATION")
                            .Bold().FontSize(10).FontColor(Colors.Indigo.Darken3).AlignCenter();
                        empCol.Item().Text(isVietnamese ? "(Xác nhận thông tin trên hệ thống)" : "(Internal Confirmation)")
                            .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                        empCol.Item().PaddingTop(6);
                        if (addendum.StaffAcceptedAt.HasValue)
                        {
                            var acceptTime = ToVietnamTime(addendum.StaffAcceptedAt.Value);
                            empCol.Item().Border(1.25f).BorderColor(Colors.Blue.Darken2).Background(Colors.Blue.Lighten5).Padding(8).Column(box =>
                            {
                                box.Item().Text(isVietnamese ? "✓ ĐÃ XÁC NHẬN BỞI NGƯỜI LAO ĐỘNG" : "CONFIRMED BY STAFF")
                                    .Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3).AlignCenter();
                                box.Item().PaddingTop(3).Text(empFullName).Bold().FontSize(10).FontColor(Colors.Blue.Darken4).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Số CCCD: {SafeValue(contract.EmployeeIdentityNoSnapshot)}"
                                            : $"National ID: {SafeValue(contract.EmployeeIdentityNoSnapshot)}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Thời điểm xác nhận: {acceptTime:dd/MM/yyyy HH:mm:ss}"
                                            : $"Confirmed at: {acceptTime:dd/MM/yyyy HH:mm:ss}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                            });
                        }
                        else
                        {
                            empCol.Item().Border(1).BorderColor(Colors.Grey.Medium).Padding(10).Column(box =>
                            {
                                box.Item().Text(isVietnamese ? "(Chờ người lao động xác nhận)" : "(Pending staff confirmation)")
                                    .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                                box.Item().PaddingTop(3).Text(empFullName).Bold().FontSize(9.5f).AlignCenter();
                            });
                        }
                    });

                    row.RelativeItem().PaddingLeft(12).Column(mgrCol =>
                    {
                        mgrCol.Item().Text(isVietnamese ? "QUẢN LÝ PHÊ DUYỆT" : "MANAGER APPROVAL")
                            .Bold().FontSize(10).FontColor(Colors.Indigo.Darken3).AlignCenter();
                        mgrCol.Item().Text(isVietnamese ? "(Phê duyệt nghiệp vụ nội bộ)" : "(Internal Workflow Approval)")
                            .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                        mgrCol.Item().PaddingTop(6);
                        if (addendum.ApprovedAt.HasValue)
                        {
                            var approveTime = ToVietnamTime(addendum.ApprovedAt.Value);
                            var mgrName = !string.IsNullOrWhiteSpace(addendum.ApprovedByNavigation?.FullName)
                                ? addendum.ApprovedByNavigation.FullName
                                : (addendum.CreatedByNavigation?.FullName ?? "Manager");
                            mgrCol.Item().Border(1.25f).BorderColor(Colors.Teal.Darken2).Background(Colors.Teal.Lighten5).Padding(8).Column(box =>
                            {
                                box.Item().Text(isVietnamese ? "✓ ĐÃ PHÊ DUYỆT BỞI QUẢN LÝ" : "APPROVED BY MANAGER")
                                    .Bold().FontSize(9.5f).FontColor(Colors.Teal.Darken3).AlignCenter();
                                box.Item().PaddingTop(3).Text(mgrName).Bold().FontSize(10).FontColor(Colors.Teal.Darken4).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Chi nhánh: {SafeValue(contract.BranchNameSnapshot)}"
                                            : $"Branch: {SafeValue(contract.BranchNameSnapshot)}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                                box.Item().PaddingTop(2).Text(
                                        isVietnamese
                                            ? $"Thời điểm phê duyệt: {approveTime:dd/MM/yyyy HH:mm:ss}"
                                            : $"Approved at: {approveTime:dd/MM/yyyy HH:mm:ss}")
                                    .FontSize(8).FontColor(Colors.Grey.Darken3).AlignCenter();
                            });
                        }
                        else
                        {
                            mgrCol.Item().Border(1).BorderColor(Colors.Grey.Medium).Padding(10).Column(box =>
                            {
                                box.Item().Text(isVietnamese ? "(Chờ quản lý phê duyệt)" : "(Pending manager approval)")
                                    .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                                box.Item().PaddingTop(3).Text(SafeValue(contract.BranchNameSnapshot)).Bold().FontSize(9.5f).AlignCenter();
                            });
                        }
                    });
                });
            });
        });
    }

    private static void ComposeFooter(IContainer container, ContractAddendum addendum, bool isVietnamese)
    {
        container.Row(row =>
        {
            row.RelativeItem()
                .Text(isVietnamese ? $"Số phụ lục: {addendum.AddendumNumber}" : $"Addendum No.: {addendum.AddendumNumber}")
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

    private static string FormatAddendumType(string? addendumType, bool isVietnamese)
    {
        if (string.Equals(addendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase))
        {
            return isVietnamese ? "Điều chỉnh theo mức lương tối thiểu vùng" : "MINIMUM_WAGE_ADJUSTMENT";
        }
        if (string.Equals(addendumType, "OTHER", StringComparison.OrdinalIgnoreCase))
        {
            return isVietnamese ? "Điều chỉnh điều khoản khác" : "OTHER";
        }
        return SafeValue(addendumType);
    }

    private static bool IsVietnameseDocument(ContractAddendum addendum, EmploymentContract contract, string? effectiveTerms)
    {
        return ContainsVietnameseChars(effectiveTerms)
            || ContainsVietnameseChars(addendum.Reason)
            || ContainsVietnameseChars(contract.ContractTerms);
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
        if (line.StartsWith("CĂN CỨ PHÁP LÝ", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("LEGAL BASIS", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("LƯU Ý VỀ PHẠM VI SỬ DỤNG", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("SCOPE OF USE", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("Điều ", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("Article ", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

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
        table.Cell().PaddingVertical(2).Text(label).Bold().FontSize(10);
        table.Cell().PaddingVertical(2).Text(value).FontSize(10);
    }
}
