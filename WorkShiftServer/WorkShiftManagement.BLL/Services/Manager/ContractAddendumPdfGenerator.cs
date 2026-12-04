using System;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WorkShiftManagement.BLL.Interfaces.Manager;
using WorkShiftManagement.DAL.Entities;

namespace WorkShiftManagement.BLL.Services.Manager;

public class ContractAddendumPdfGenerator : IContractAddendumPdfGenerator
{
    public byte[] GeneratePdf(ContractAddendum addendum, EmploymentContract contract, bool isPreview = false)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10.5f).FontFamily(Fonts.Arial));

                page.Header().Element(c => ComposeHeader(c, addendum, contract, isPreview));
                page.Content().Element(c => ComposeContent(c, addendum, contract));
                page.Footer().Element(c => ComposeFooter(c, addendum));
            });
        });

        return document.GeneratePdf();
    }

    private static void ComposeHeader(IContainer container, ContractAddendum addendum, EmploymentContract contract, bool isPreview)
    {
        container.Column(col =>
        {
            col.Item().AlignCenter().Text("SOCIALIST REPUBLIC OF VIETNAM").Bold().FontSize(11);
            col.Item().AlignCenter().Text("Independence - Freedom - Happiness").Bold().FontSize(10.5f).Underline();
            col.Item().PaddingTop(14).AlignCenter().Text("EMPLOYMENT CONTRACT ADDENDUM").Bold().FontSize(15).FontColor(Colors.Indigo.Darken2);

            if (isPreview)
            {
                col.Item().PaddingTop(3).AlignCenter().Text("(PREVIEW DRAFT — NOT YET ISSUED)").Bold().FontSize(9.5f).FontColor(Colors.Red.Medium);
            }

            col.Item().PaddingTop(4).AlignCenter().Text($"Addendum No.: {addendum.AddendumNumber}  |  Original Contract No.: {contract.ContractNumber}").Italic().FontSize(9.5f);
            col.Item().PaddingTop(2).AlignCenter().Text($"Document Status: {addendum.Status}").Bold().FontSize(9).FontColor(Colors.Grey.Darken2);
            col.Item().PaddingTop(10).LineHorizontal(1).LineColor(Colors.Grey.Medium);
        });
    }

    private static void ComposeContent(IContainer container, ContractAddendum addendum, EmploymentContract contract)
    {
        var empFullName = !string.IsNullOrWhiteSpace(contract.EmployeeFullNameSnapshot)
            ? contract.EmployeeFullNameSnapshot
            : (contract.User?.FullName ?? "Employee");

        container.PaddingVertical(12).Column(col =>
        {
            col.Item().Text("1. EMPLOYER INFORMATION").Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(160); c.RelativeColumn(); });
                AddTableRow(table, "Branch:", contract.BranchNameSnapshot);
                AddTableRow(table, "Branch Address:", contract.BranchAddressSnapshot);
                AddTableRow(table, "Region:", contract.RegionNameSnapshot);
            });

            col.Item().PaddingTop(10).Text("2. EMPLOYEE INFORMATION").Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(160); c.RelativeColumn(); });
                AddTableRow(table, "Full Name:", empFullName);
                AddTableRow(table, "National ID:", contract.EmployeeIdentityNoSnapshot);
                AddTableRow(table, "Phone:", contract.EmployeePhoneSnapshot);
                AddTableRow(table, "Position:", contract.EmployeePositionSnapshot);
            });

            col.Item().PaddingTop(10).Text("3. ADDENDUM DETAILS").Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(4).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(160); c.RelativeColumn(); });
                AddTableRow(table, "Addendum Type:", addendum.AddendumType);
                AddTableRow(table, "Original Contract:", contract.ContractNumber);
                AddTableRow(table, "Effective Date:", addendum.EffectiveFrom.ToString("dd/MM/yyyy"));
                AddTableRow(table, "Reason:", addendum.Reason);

                if (string.Equals(addendum.AddendumType, "MINIMUM_WAGE_ADJUSTMENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (addendum.RegionalMinimumWage != null)
                    {
                        AddTableRow(table, "Minimum Wage Rule:", addendum.RegionalMinimumWage.WageName);
                    }
                    if (addendum.MinimumHourlyRateSnapshot.HasValue)
                    {
                        AddTableRow(table, "Regional Minimum Rate:", $"{addendum.MinimumHourlyRateSnapshot.Value:N0} VND/hour");
                    }
                    if (addendum.OldHourlyRate.HasValue)
                    {
                        AddTableRow(table, "Old Hourly Rate:", $"{addendum.OldHourlyRate.Value:N0} VND/hour");
                    }
                    if (addendum.NewHourlyRate.HasValue)
                    {
                        AddTableRow(table, "New Hourly Rate:", $"{addendum.NewHourlyRate.Value:N0} VND/hour");
                    }
                }
            });

            if (!string.IsNullOrWhiteSpace(addendum.Terms))
            {
                col.Item().PaddingTop(10).Text("4. SPECIFIC TERMS").Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
                col.Item().PaddingTop(4).Background(Colors.Grey.Lighten4).Padding(10).Text(addendum.Terms).FontSize(10);
            }

            col.Item().PaddingTop(18).Text("CONFIRMATION & APPROVAL RECORD").Bold().FontSize(11.5f).FontColor(Colors.Indigo.Darken2);
            col.Item().PaddingTop(8).Row(row =>
            {
                row.RelativeItem().PaddingRight(12).Column(empCol =>
                {
                    empCol.Item().Text("EMPLOYEE CONFIRMATION").Bold().FontSize(10).FontColor(Colors.Indigo.Darken3).AlignCenter();
                    empCol.Item().PaddingTop(6);
                    if (addendum.StaffAcceptedAt.HasValue)
                    {
                        var acceptTime = addendum.StaffAcceptedAt.Value.AddHours(7);
                        empCol.Item().Border(1).BorderColor(Colors.Blue.Darken2).Background(Colors.Blue.Lighten5).Padding(8).Column(box =>
                        {
                            box.Item().Text("CONFIRMED BY STAFF").Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3).AlignCenter();
                            box.Item().PaddingTop(3).Text(empFullName).Bold().FontSize(10).AlignCenter();
                            box.Item().PaddingTop(2).Text($"Confirmed at: {acceptTime:dd/MM/yyyy HH:mm:ss}").FontSize(8).AlignCenter();
                        });
                    }
                    else
                    {
                        empCol.Item().Border(1).BorderColor(Colors.Grey.Medium).Padding(10).Column(box =>
                        {
                            box.Item().Text("(Pending staff confirmation)").FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                            box.Item().PaddingTop(3).Text(empFullName).Bold().FontSize(9.5f).AlignCenter();
                        });
                    }
                });

                row.RelativeItem().PaddingLeft(12).Column(mgrCol =>
                {
                    mgrCol.Item().Text("MANAGER APPROVAL").Bold().FontSize(10).FontColor(Colors.Indigo.Darken3).AlignCenter();
                    mgrCol.Item().PaddingTop(6);
                    if (addendum.ApprovedAt.HasValue)
                    {
                        var approveTime = addendum.ApprovedAt.Value.AddHours(7);
                        var mgrName = !string.IsNullOrWhiteSpace(addendum.ApprovedByNavigation?.FullName)
                            ? addendum.ApprovedByNavigation.FullName
                            : (addendum.CreatedByNavigation?.FullName ?? "Manager");
                        mgrCol.Item().Border(1).BorderColor(Colors.Green.Darken2).Background(Colors.Green.Lighten5).Padding(8).Column(box =>
                        {
                            box.Item().Text("APPROVED BY MANAGER").Bold().FontSize(9.5f).FontColor(Colors.Green.Darken3).AlignCenter();
                            box.Item().PaddingTop(3).Text($"Approved by: {mgrName}").Bold().FontSize(9.5f).AlignCenter();
                            box.Item().PaddingTop(2).Text($"Approved at: {approveTime:dd/MM/yyyy HH:mm:ss}").FontSize(8).AlignCenter();
                        });
                    }
                    else
                    {
                        mgrCol.Item().Border(1).BorderColor(Colors.Grey.Medium).Padding(10).Column(box =>
                        {
                            box.Item().Text("(Pending manager approval)").FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                            box.Item().PaddingTop(3).Text(contract.BranchNameSnapshot).Bold().FontSize(9.5f).AlignCenter();
                        });
                    }
                });
            });
        });
    }

    private static void ComposeFooter(IContainer container, ContractAddendum addendum)
    {
        container.Row(row =>
        {
            row.RelativeItem().Text($"Addendum No.: {addendum.AddendumNumber}").FontSize(8).FontColor(Colors.Grey.Medium);
            row.RelativeItem().AlignRight().Text(x =>
            {
                x.Span("Page ").FontSize(8).FontColor(Colors.Grey.Medium);
                x.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium);
                x.Span(" / ").FontSize(8).FontColor(Colors.Grey.Medium);
                x.TotalPages().FontSize(8).FontColor(Colors.Grey.Medium);
            });
        });
    }

    private static void AddTableRow(TableDescriptor table, string label, string value)
    {
        table.Cell().PaddingVertical(2).Text(label).Bold().FontSize(10);
        table.Cell().PaddingVertical(2).Text(value).FontSize(10);
    }
}
