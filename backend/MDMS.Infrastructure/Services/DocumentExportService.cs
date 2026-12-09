using System.Globalization;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Generates RFC 4180 CSV (with formula-injection protection) and multipage QuestPDF documents
/// for reports, bills, and audit logs.
/// </summary>
public sealed class DocumentExportService(
    IReportReadService reportReadService,
    IBillReadService billReadService,
    IAuditLogReadService auditLogReadService,
    IPaymentReadService paymentReadService,
    ICurrentUserService? currentUserService = null,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : IDocumentExportService
{
    private async Task EnsureExportPermissionAsync(CancellationToken cancellationToken)
    {
        if (currentUserService?.CurrentUser is { } actor && rolePermissionEvaluator is not null)
        {
            await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.ReportsExport, cancellationToken);
        }
    }
    static DocumentExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public async Task<ScopedReadResult<ExportFileDto>> ExportZoneUsageAsync(
        int zoneId,
        DateOnly? from,
        DateOnly? to,
        int? meterId,
        int? userId,
        PagedQuery query,
        string format,
        CancellationToken cancellationToken = default)
    {
        await EnsureExportPermissionAsync(cancellationToken);
        var firstPage = await reportReadService.GetZoneUsageReportAsync(
            zoneId,
            from,
            to,
            meterId,
            userId,
            query with { Page = 1, PageSize = PagedQuery.MaxPageSize },
            cancellationToken);

        if (firstPage is null)
        {
            return ScopedReadResult<ExportFileDto>.NotFound("Zone or scoped resource not found");
        }

        var allRows = new List<ZoneUsageReportRowDto>(firstPage.MeterSummaries.TotalCount);
        allRows.AddRange(firstPage.MeterSummaries.Items);

        for (var page = 2; page <= firstPage.MeterSummaries.TotalPages; page++)
        {
            var next = await reportReadService.GetZoneUsageReportAsync(
                zoneId,
                from,
                to,
                meterId,
                userId,
                query with { Page = page, PageSize = PagedQuery.MaxPageSize },
                cancellationToken);
            if (next is not null)
            {
                allRows.AddRange(next.MeterSummaries.Items);
            }
        }

        var headers = new[]
        {
            "MeterNumber",
            "OwnerName",
            "Status",
            "TariffCategory",
            "TotalConsumptionKwh",
            "AverageDailyKwh",
            "ReadingCount",
            "LastReadingAt",
            "LastReadingValue"
        };

        var rows = allRows.Select(r => new string?[]
        {
            r.MeterNumber,
            r.OwnerName,
            r.Status,
            r.TariffCategory ?? "-",
            r.TotalConsumptionKwh.ToString("0.00", CultureInfo.InvariantCulture),
            r.AverageDailyKwh.ToString("0.00", CultureInfo.InvariantCulture),
            r.ReadingCount.ToString(CultureInfo.InvariantCulture),
            r.LastReadingAt?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? "-",
            r.LastReadingValue?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-"
        }).ToList();

        var baseName = $"zone-usage-zone-{firstPage.ZoneId}-{firstPage.From:yyyyMMdd}-to-{firstPage.To:yyyyMMdd}";
        if (IsPdf(format))
        {
            var summary = new (string Label, string Value)[]
            {
                ("Zone", $"{firstPage.ZoneName} (#{firstPage.ZoneId})"),
                ("Period", $"{firstPage.From:yyyy-MM-dd} to {firstPage.To:yyyy-MM-dd}"),
                ("Total Consumption", $"{firstPage.TotalConsumptionKwh:0.00} {firstPage.Unit}"),
                ("Avg Daily Consumption", $"{firstPage.AverageDailyConsumptionKwh:0.00} {firstPage.Unit}"),
                ("Meters (Active/Total)", $"{firstPage.ActiveMeterCount} / {firstPage.MeterCount}"),
                ("Readings in Period", firstPage.ReadingCount.ToString(CultureInfo.InvariantCulture))
            };

            var pdf = RenderTablePdf(
                title: "Zone Consumption Report",
                subtitle: $"Zone: {firstPage.ZoneName} | Period: {firstPage.From:yyyy-MM-dd} to {firstPage.To:yyyy-MM-dd}",
                summaryItems: summary,
                headers: ["Meter #", "Customer", "Status", "Tariff", "Total (kWh)", "Avg/Day (kWh)", "Readings", "Last Reading At", "Last Value"],
                columnWeights: [1.3f, 1.8f, 0.9f, 1.0f, 1.0f, 1.0f, 0.8f, 1.5f, 0.9f],
                rows: rows,
                emptyMessage: "No meters matched the selected filters.");

            return ScopedReadResult<ExportFileDto>.Ok(new ExportFileDto(pdf, "application/pdf", $"{baseName}.pdf"));
        }

        var csv = CsvUtility.WriteCsv(headers, rows);
        return ScopedReadResult<ExportFileDto>.Ok(new ExportFileDto(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", $"{baseName}.csv"));
    }

    public async Task<ScopedReadResult<ExportFileDto>> ExportMeterUsageAsync(
        int meterId,
        DateOnly? from,
        DateOnly? to,
        PagedQuery query,
        string format,
        CancellationToken cancellationToken = default)
    {
        await EnsureExportPermissionAsync(cancellationToken);
        var firstPage = await reportReadService.GetMeterUsageReportAsync(
            meterId,
            from,
            to,
            query with { Page = 1, PageSize = PagedQuery.MaxPageSize },
            cancellationToken);

        if (firstPage is null)
        {
            return ScopedReadResult<ExportFileDto>.NotFound("Meter not found");
        }

        var allRows = new List<MeterReadingReportRowDto>(firstPage.Readings.TotalCount);
        allRows.AddRange(firstPage.Readings.Items);

        for (var page = 2; page <= firstPage.Readings.TotalPages; page++)
        {
            var next = await reportReadService.GetMeterUsageReportAsync(
                meterId,
                from,
                to,
                query with { Page = page, PageSize = PagedQuery.MaxPageSize },
                cancellationToken);
            if (next is not null)
            {
                allRows.AddRange(next.Readings.Items);
            }
        }

        var headers = new[]
        {
            "ReadingId",
            "ReadingTimeUtc",
            "ReadingValue",
            "ConsumptionKwh",
            "Source",
            "Notes"
        };

        var rows = allRows.Select(r => new string?[]
        {
            r.ReadingId.ToString(CultureInfo.InvariantCulture),
            r.ReadingTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture),
            r.ReadingValue.ToString("0.00", CultureInfo.InvariantCulture),
            r.Consumption?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-",
            r.Source ?? "-",
            r.Notes ?? string.Empty
        }).ToList();

        var safeMeter = SanitizeFileToken(firstPage.MeterNumber);
        var baseName = $"meter-usage-{safeMeter}-{firstPage.From:yyyyMMdd}-to-{firstPage.To:yyyyMMdd}";
        if (IsPdf(format))
        {
            var summary = new (string Label, string Value)[]
            {
                ("Meter", $"{firstPage.MeterNumber} ({firstPage.Status})"),
                ("Customer", firstPage.OwnerName),
                ("Zone", firstPage.ZoneName),
                ("Period", $"{firstPage.From:yyyy-MM-dd} to {firstPage.To:yyyy-MM-dd}"),
                ("Total Consumption", $"{firstPage.TotalConsumptionKwh:0.00} {firstPage.Unit}"),
                ("Total Readings", firstPage.ReadingCount.ToString(CultureInfo.InvariantCulture))
            };

            var pdf = RenderTablePdf(
                title: "Meter Consumption & Reading Report",
                subtitle: $"Meter: {firstPage.MeterNumber} | Owner: {firstPage.OwnerName} | Period: {firstPage.From:yyyy-MM-dd} to {firstPage.To:yyyy-MM-dd}",
                summaryItems: summary,
                headers: ["Reading ID", "Timestamp (UTC)", "Reading Value", "Consumption (kWh)", "Source", "Notes"],
                columnWeights: [0.9f, 1.7f, 1.1f, 1.2f, 1.0f, 2.0f],
                rows: rows,
                emptyMessage: "No readings found for the selected period.");

            return ScopedReadResult<ExportFileDto>.Ok(new ExportFileDto(pdf, "application/pdf", $"{baseName}.pdf"));
        }

        var csv = CsvUtility.WriteCsv(headers, rows);
        return ScopedReadResult<ExportFileDto>.Ok(new ExportFileDto(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", $"{baseName}.csv"));
    }

    public async Task<ExportFileDto> ExportZoneComparisonAsync(
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        string format,
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureExportPermissionAsync(cancellationToken);
        var report = await reportReadService.GetZoneComparisonReportAsync(timeRange, from, to, cancellationToken);
        if (zoneId.HasValue)
        {
            var selectedZone = report.Zones.FirstOrDefault(zone => zone.ZoneId == zoneId.Value);
            IReadOnlyList<ZoneComparisonItemDto> selectedZones = selectedZone is null
                ? Array.Empty<ZoneComparisonItemDto>()
                : new[] { selectedZone };
            report = report with
            {
                Zones = selectedZones,
                TotalCurrentKwh = selectedZone?.CurrentTotalKwh ?? 0m,
                TotalPreviousKwh = selectedZone?.PreviousTotalKwh ?? 0m,
                NetworkAveragePerMeterKwh = selectedZone?.CurrentAvgPerMeterKwh ?? 0m,
                HasData = selectedZone?.HasData ?? false
            };
        }

        var headers = new[]
        {
            "ZoneId",
            "ZoneName",
            "Status",
            "MeterCount",
            "ActiveMeterCount",
            "CurrentTotalKwh",
            "PreviousTotalKwh",
            "CurrentAvgPerMeterKwh",
            "PreviousAvgPerMeterKwh",
            "ChangePercent"
        };

        var rows = report.Zones.Select(z => new string?[]
        {
            z.ZoneId.ToString(CultureInfo.InvariantCulture),
            z.ZoneName,
            z.Status,
            z.MeterCount.ToString(CultureInfo.InvariantCulture),
            z.ActiveMeterCount.ToString(CultureInfo.InvariantCulture),
            z.CurrentTotalKwh.ToString("0.00", CultureInfo.InvariantCulture),
            z.PreviousTotalKwh.ToString("0.00", CultureInfo.InvariantCulture),
            z.CurrentAvgPerMeterKwh.ToString("0.00", CultureInfo.InvariantCulture),
            z.PreviousAvgPerMeterKwh?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-",
            z.ChangePercent?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-"
        }).ToList();

        var baseName = $"zone-comparison-{report.TimeRange.ToLowerInvariant()}-{report.From:yyyyMMdd}-to-{report.To:yyyyMMdd}";
        if (IsPdf(format))
        {
            var summary = new (string Label, string Value)[]
            {
                ("Time Range", report.TimeRange),
                ("Current Period", $"{report.From:yyyy-MM-dd} to {report.To:yyyy-MM-dd}"),
                ("Previous Period", $"{report.PreviousFrom:yyyy-MM-dd} to {report.PreviousTo:yyyy-MM-dd}"),
                ("Total Current", $"{report.TotalCurrentKwh:0.00} {report.Unit}"),
                ("Total Previous", $"{report.TotalPreviousKwh:0.00} {report.Unit}"),
                ("Network Avg / Meter", $"{report.NetworkAveragePerMeterKwh:0.00} {report.Unit}")
            };

            var pdf = RenderTablePdf(
                title: "Enterprise Zone Comparison Report",
                subtitle: $"Range: {report.TimeRange} | Period: {report.From:yyyy-MM-dd} to {report.To:yyyy-MM-dd}",
                summaryItems: summary,
                headers: ["ID", "Zone Name", "Status", "Meters", "Active", "Current (kWh)", "Previous (kWh)", "Avg/Meter", "Prev Avg", "Delta %"],
                columnWeights: [0.5f, 1.4f, 0.9f, 0.7f, 0.7f, 1.1f, 1.1f, 1.0f, 0.9f, 0.8f],
                rows: rows,
                emptyMessage: "No zones available for comparison.");

            return new ExportFileDto(pdf, "application/pdf", $"{baseName}.pdf");
        }

        var csv = CsvUtility.WriteCsv(headers, rows);
        return new ExportFileDto(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", $"{baseName}.csv");
    }

    public async Task<ExportFileDto?> ExportBillPdfAsync(
        int billId,
        int? userId,
        int? zoneId,
        CancellationToken cancellationToken = default)
    {
        var bill = await billReadService.GetDetailsAsync(billId, userId, zoneId, cancellationToken);
        if (bill is null)
        {
            return null;
        }

        var generatedAtIst = ReportingTimeHelper.ToIstDateTime(bill.GeneratedAtUtc ?? DateTime.UtcNow);
        var metersDisplay = !string.IsNullOrWhiteSpace(bill.MeterNumber)
            ? bill.MeterNumber
            : bill.MeterNumbers.Count > 0 ? string.Join(", ", bill.MeterNumbers) : "N/A";
        var periodLabel = bill.BillingPeriodStart.HasValue && bill.BillingPeriodEnd.HasValue
            ? $"{bill.BillingMonth:MMMM yyyy} ({bill.BillingPeriodStart:yyyy-MM-dd} to {bill.BillingPeriodEnd:yyyy-MM-dd})"
            : bill.BillingMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        var tariffLabel = BuildTariffSummaryLabel(bill);

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor("#1F2937"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MDMS Electricity Bill Statement").FontSize(16).Bold().FontColor("#9A4D1E");
                            left.Item().Text($"Bill #{bill.BillId} — Billing Period: {periodLabel}").FontSize(10).FontColor("#4B5563");
                        });
                        row.ConstantItem(170).AlignRight().Column(right =>
                        {
                            right.Item().Text($"Status: {bill.Status}").FontSize(10).Bold();
                            right.Item().Text($"Generated: {generatedAtIst:yyyy-MM-dd HH:mm} IST").FontSize(8).FontColor("#6B7280");
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1).LineColor("#E5E7EB");
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(12);

                    col.Item().Border(1).BorderColor("#E5E7EB").Background("#F9FAFB").Padding(10).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Spacing(3);
                            left.Item().Text("Customer & Meter Details").Bold().FontColor("#111827");
                            left.Item().Text($"Customer: {bill.CustomerName}");
                            left.Item().Text($"Email: {bill.CustomerEmail}");
                            if (!string.IsNullOrWhiteSpace(bill.CustomerPhone))
                            {
                                left.Item().Text($"Phone: {bill.CustomerPhone}");
                            }
                            left.Item().Text($"Zone: {bill.ZoneName ?? "N/A"}");
                            left.Item().Text($"Meter(s): {metersDisplay}");
                        });

                        row.ConstantItem(220).Column(right =>
                        {
                            right.Spacing(3);
                            right.Item().Text("Billing Summary").Bold().FontColor("#111827");
                            right.Item().Text($"Tariff: {tariffLabel}");
                            right.Item().Text($"Due Date: {bill.DueDate:yyyy-MM-dd}");
                            right.Item().Text($"Paid On: {(bill.PaidOn.HasValue ? bill.PaidOn.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "Unpaid")}");
                            right.Item().Text($"Total Consumption: {bill.TotalConsumptionKwh:0.######} kWh");
                            if (bill.EnergyCharge.HasValue)
                            {
                                right.Item().Text($"Energy Charge: {bill.Currency} {bill.EnergyCharge.Value:0.00}");
                            }
                            if (bill.FixedCharge.HasValue)
                            {
                                right.Item().Text($"Fixed Charge: {bill.Currency} {bill.FixedCharge.Value:0.00}");
                            }
                            if (bill.TaxAmount.HasValue)
                            {
                                right.Item().Text($"Tax: {bill.Currency} {bill.TaxAmount.Value:0.00}");
                            }
                            if (bill.LateFee.HasValue)
                            {
                                right.Item().Text($"Late Fee: {bill.Currency} {bill.LateFee.Value:0.00}");
                            }
                            right.Item().Text($"Total Amount: {bill.Currency} {bill.TotalAmount:0.00}").FontSize(11).Bold().FontColor("#9A4D1E");
                        });
                    });

                    col.Item().Text("Daily Consumption Breakdown").FontSize(11).Bold().FontColor("#111827");

                    if (bill.BillDays.Count == 0)
                    {
                        col.Item().Padding(10).Background("#FEF3C7").Text("No daily consumption records are attached to this bill.");
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(1.4f);
                                columns.RelativeColumn(1.4f);
                                columns.RelativeColumn(1.4f);
                                columns.RelativeColumn(1.4f);
                            });

                            table.Header(header =>
                            {
                                foreach (var h in new[] { "Reading Date", "Meter Reading", "Consumption (kWh)", $"Cost ({bill.Currency})" })
                                {
                                    header.Cell().Background("#9A4D1E").Padding(6).Text(h).Bold().FontColor("#FFFFFF").FontSize(9);
                                }
                            });

                            for (var i = 0; i < bill.BillDays.Count; i++)
                            {
                                var day = bill.BillDays[i];
                                var bg = i % 2 == 0 ? "#FFFFFF" : "#F9FAFB";
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(5).Text(day.ReadingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(5).AlignRight().Text(day.MeterReading.ToString("0.00", CultureInfo.InvariantCulture));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(5).AlignRight().Text(day.Consumption.ToString("0.00", CultureInfo.InvariantCulture));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(5).AlignRight().Text(day.Cost.ToString("0.00", CultureInfo.InvariantCulture));
                            }

                            table.Footer(footer =>
                            {
                                footer.Cell().Background("#F3F4F6").Padding(6).Text("Total").Bold();
                                footer.Cell().Background("#F3F4F6").Padding(6).Text(string.Empty);
                                footer.Cell().Background("#F3F4F6").Padding(6).AlignRight().Text($"{bill.TotalConsumptionKwh:0.00} kWh").Bold();
                                footer.Cell().Background("#F3F4F6").Padding(6).AlignRight().Text($"{bill.Currency} {bill.TotalAmount:0.00}").Bold();
                            });
                        });
                    }
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("MDMS — Meter Data Management System | Page ").FontSize(8).FontColor("#6B7280");
                    text.CurrentPageNumber().FontSize(8).FontColor("#6B7280");
                    text.Span(" of ").FontSize(8).FontColor("#6B7280");
                    text.TotalPages().FontSize(8).FontColor("#6B7280");
                });
            });
        }).GeneratePdf();

        return new ExportFileDto(
            pdfBytes,
            "application/pdf",
            $"bill-{bill.BillId}-{bill.BillingMonth:yyyy-MM}.pdf");
    }

    public async Task<MutationResult<ExportFileDto>> ExportPaymentReceiptPdfAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
    {
        var receiptResult = await paymentReadService.GetReceiptDocumentAsync(paymentTransactionId, cancellationToken);
        if (!receiptResult.Succeeded || receiptResult.Value is null)
        {
            return new MutationResult<ExportFileDto>(false, null, receiptResult.Error);
        }

        var r = receiptResult.Value;
        var paidAtIst = ReportingTimeHelper.ToIstDateTime(r.CompletedAtUtc);
        var periodLabel = $"{r.BillingMonth:MMMM yyyy} ({r.BillingPeriodStart:yyyy-MM-dd} to {r.BillingPeriodEnd:yyyy-MM-dd})";

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor("#1F2937"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MDMS Payment Receipt").FontSize(16).Bold().FontColor("#9A4D1E");
                            left.Item().Text($"Receipt {r.ReceiptNumber} — Bill #{r.BillId}").FontSize(10).FontColor("#4B5563");
                        });
                        row.ConstantItem(190).AlignRight().Column(right =>
                        {
                            right.Item().Text($"Status: {r.Status}").FontSize(10).Bold().FontColor("#065F46");
                            right.Item().Text($"Paid: {paidAtIst:yyyy-MM-dd HH:mm:ss} IST").FontSize(8).FontColor("#6B7280");
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1).LineColor("#E5E7EB");
                });

                page.Content().PaddingVertical(14).Column(col =>
                {
                    col.Spacing(14);

                    col.Item().Border(1).BorderColor("#E5E7EB").Background("#F9FAFB").Padding(12).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Spacing(3);
                            left.Item().Text("Customer & Meter Details").Bold().FontColor("#111827");
                            left.Item().Text($"Customer: {r.CustomerName}");
                            if (!string.IsNullOrWhiteSpace(r.CustomerEmail))
                            {
                                left.Item().Text($"Email: {r.CustomerEmail}");
                            }
                            left.Item().Text($"Zone: {r.ZoneName ?? "N/A"}");
                            left.Item().Text($"Meter: {r.MeterNumber}");
                            left.Item().Text($"Billing Period: {periodLabel}");
                        });

                        row.ConstantItem(230).Column(right =>
                        {
                            right.Spacing(3);
                            right.Item().Text("Payment Reference").Bold().FontColor("#111827");
                            right.Item().Text($"Receipt No: {r.ReceiptNumber}");
                            right.Item().Text($"Transaction ID: #{r.PaymentTransactionId}");
                            right.Item().Text($"Provider: {r.Provider}");
                            right.Item().Text($"Method: {(string.IsNullOrWhiteSpace(r.PaymentMethod) ? "N/A" : r.PaymentMethod)}");
                            if (!string.IsNullOrWhiteSpace(r.GatewayPaymentId))
                            {
                                right.Item().Text($"Gateway Ref: {r.GatewayPaymentId}");
                            }
                            if (!string.IsNullOrWhiteSpace(r.GatewayOrderId))
                            {
                                right.Item().Text($"Order Ref: {r.GatewayOrderId}");
                            }
                            right.Item().Text($"Paid UTC: {r.CompletedAtUtc:yyyy-MM-dd HH:mm:ss} UTC");
                        });
                    });

                    col.Item().Text("Settled Charge Summary").FontSize(11).Bold().FontColor("#111827");

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3f);
                            columns.RelativeColumn(1.4f);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background("#9A4D1E").Padding(6).Text("Component").Bold().FontColor("#FFFFFF").FontSize(9);
                            header.Cell().Background("#9A4D1E").Padding(6).AlignRight().Text($"Amount ({r.Currency})").Bold().FontColor("#FFFFFF").FontSize(9);
                        });

                        var lines = new List<(string Label, decimal Value)>
                        {
                            ($"Energy Charge ({r.TariffMode}, {r.TotalConsumption:0.######} kWh)", r.EnergyCharge),
                            ("Fixed Charge", r.FixedCharge),
                            ("Electricity Tax", r.TaxAmount),
                            ("Late Fee", r.LateFee)
                        };

                        for (var i = 0; i < lines.Count; i++)
                        {
                            var bg = i % 2 == 0 ? "#FFFFFF" : "#F9FAFB";
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(6).Text(lines[i].Label);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(6).AlignRight().Text(lines[i].Value.ToString("0.00", CultureInfo.InvariantCulture));
                        }

                        table.Footer(footer =>
                        {
                            footer.Cell().Background("#F3F4F6").Padding(7).Text("Total Paid").Bold().FontColor("#111827");
                            footer.Cell().Background("#F3F4F6").Padding(7).AlignRight().Text($"{r.Currency} {r.Amount:0.00}").FontSize(11).Bold().FontColor("#9A4D1E");
                        });
                    });

                    col.Item().PaddingTop(4).Text("This is an electronically generated receipt from MDMS based on persisted payment verification records. No payment card credentials are stored or printed.")
                        .FontSize(8)
                        .FontColor("#6B7280");
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("MDMS — Meter Data Management System | Page ").FontSize(8).FontColor("#6B7280");
                    text.CurrentPageNumber().FontSize(8).FontColor("#6B7280");
                    text.Span(" of ").FontSize(8).FontColor("#6B7280");
                    text.TotalPages().FontSize(8).FontColor("#6B7280");
                });
            });
        }).GeneratePdf();

        var safeToken = SanitizeFileToken(r.ReceiptNumber);
        if (string.IsNullOrWhiteSpace(safeToken))
        {
            safeToken = $"payment-{r.PaymentTransactionId}";
        }

        return MutationResult<ExportFileDto>.Ok(new ExportFileDto(
            pdfBytes,
            "application/pdf",
            $"payment-receipt-{safeToken}.pdf"));
    }

    public async Task<ScopedReadResult<ExportFileDto>> ExportAuditLogsAsync(
        AuditLogPagedQuery query,
        string format,
        CancellationToken cancellationToken = default)
    {
        await EnsureExportPermissionAsync(cancellationToken);
        var filtered = await auditLogReadService.GetAllFilteredAsync(query, cancellationToken);
        if (filtered.Value is null)
        {
            return ScopedReadResult<ExportFileDto>.NotFound(filtered.NotFoundMessage!);
        }

        var headers = new[]
        {
            "LogId",
            "TimestampUtc",
            "ActorUserId",
            "ActorName",
            "ActorEmail",
            "ActorRole",
            "Action",
            "Resource",
            "Outcome"
        };

        var rows = filtered.Value.Select(a => new string?[]
        {
            a.LogId.ToString(CultureInfo.InvariantCulture),
            a.Timestamp?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? "-",
            a.UserId?.ToString(CultureInfo.InvariantCulture) ?? "-",
            a.UserName ?? "System",
            a.UserEmail ?? "-",
            a.UserRole ?? "-",
            a.Action,
            a.Resource ?? "-",
            a.Status ?? "-"
        }).ToList();

        if (IsPdf(format))
        {
            var periodLabel = query.From.HasValue && query.To.HasValue
                ? $"{query.From.Value:yyyy-MM-dd} to {query.To.Value:yyyy-MM-dd}"
                : query.From.HasValue
                    ? $"From {query.From.Value:yyyy-MM-dd}"
                    : query.To.HasValue
                        ? $"Up to {query.To.Value:yyyy-MM-dd}"
                        : "All dates";

            var summary = new (string Label, string Value)[]
            {
                ("Period", periodLabel),
                ("Action Filter", string.IsNullOrWhiteSpace(query.Action) ? "All" : query.Action.Trim()),
                ("Outcome Filter", string.IsNullOrWhiteSpace(query.Status) ? "All" : query.Status.Trim()),
                ("Total Records", rows.Count.ToString(CultureInfo.InvariantCulture))
            };

            var pdf = RenderTablePdf(
                title: "Enterprise Audit Log Export",
                subtitle: $"Period: {periodLabel} | Records: {rows.Count}",
                summaryItems: summary,
                headers: ["Log ID", "Timestamp (UTC)", "User ID", "Actor", "Email", "Role", "Action", "Resource", "Outcome"],
                columnWeights: [0.7f, 1.5f, 0.7f, 1.3f, 1.6f, 1.0f, 1.3f, 1.2f, 0.8f],
                rows: rows,
                emptyMessage: "No audit log entries matched the selected filters.",
                landscape: true);

            return ScopedReadResult<ExportFileDto>.Ok(new ExportFileDto(pdf, "application/pdf", "audit-logs-export.pdf"));
        }

        var csv = CsvUtility.WriteCsv(headers, rows);
        return ScopedReadResult<ExportFileDto>.Ok(new ExportFileDto(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", "audit-logs-export.csv"));
    }

    private static byte[] RenderTablePdf(
        string title,
        string subtitle,
        IReadOnlyList<(string Label, string Value)> summaryItems,
        IReadOnlyList<string> headers,
        IReadOnlyList<float> columnWeights,
        IReadOnlyList<string?[]> rows,
        string emptyMessage,
        bool landscape = false)
    {
        var generatedAtIst = ReportingTimeHelper.ToIstDateTime(DateTime.UtcNow);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor("#1F2937"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text(title).FontSize(15).Bold().FontColor("#9A4D1E");
                            left.Item().Text(subtitle).FontSize(9).FontColor("#4B5563");
                        });
                        row.ConstantItem(170).AlignRight().Text($"Generated: {generatedAtIst:yyyy-MM-dd HH:mm} IST")
                            .FontSize(8).FontColor("#6B7280");
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor("#E5E7EB");
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);

                    if (summaryItems.Count > 0)
                    {
                        col.Item().Border(1).BorderColor("#E5E7EB").Background("#F9FAFB").Padding(8).Row(row =>
                        {
                            foreach (var item in summaryItems)
                            {
                                row.RelativeItem().Column(c =>
                                {
                                    c.Item().Text(item.Label).FontSize(7.5f).FontColor("#6B7280");
                                    c.Item().Text(item.Value).FontSize(9).Bold().FontColor("#111827");
                                });
                            }
                        });
                    }

                    if (rows.Count == 0)
                    {
                        col.Item().Padding(10).Background("#FEF3C7").Text(emptyMessage);
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                foreach (var weight in columnWeights)
                                {
                                    columns.RelativeColumn(weight);
                                }
                            });

                            table.Header(header =>
                            {
                                foreach (var h in headers)
                                {
                                    header.Cell().Background("#9A4D1E").Padding(5).Text(h).Bold().FontColor("#FFFFFF").FontSize(8);
                                }
                            });

                            for (var r = 0; r < rows.Count; r++)
                            {
                                var rowCells = rows[r];
                                var bg = r % 2 == 0 ? "#FFFFFF" : "#F9FAFB";
                                for (var c = 0; c < headers.Count; c++)
                                {
                                    var text = c < rowCells.Length ? rowCells[c] ?? string.Empty : string.Empty;
                                    table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(4).Text(text).FontSize(8);
                                }
                            }
                        });
                    }
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("MDMS — Meter Data Management System | Page ").FontSize(8).FontColor("#6B7280");
                    text.CurrentPageNumber().FontSize(8).FontColor("#6B7280");
                    text.Span(" of ").FontSize(8).FontColor("#6B7280");
                    text.TotalPages().FontSize(8).FontColor("#6B7280");
                });
            });
        }).GeneratePdf();
    }

    private static string BuildTariffSummaryLabel(BillDetailDto bill)
    {
        if (!string.IsNullOrWhiteSpace(bill.TariffSnapshotJson))
        {
            try
            {
                var snap = TariffSnapshotDocument.Deserialize(bill.TariffSnapshotJson);
                return string.Equals(snap.Mode, nameof(TariffMode.Fixed), StringComparison.OrdinalIgnoreCase)
                    ? $"Fixed ({snap.FixedRatePerKwh:0.00}/kWh)"
                    : $"Slab ({snap.Slab1Rate:0.00}/{snap.Slab2Rate:0.00}/{snap.Slab3Rate:0.00}, Tax {snap.TaxRate * 100m:0.##}%)";
            }
            catch
            {
            }
        }

        return string.IsNullOrWhiteSpace(bill.TariffMode) ? "Slab" : bill.TariffMode;
    }

    private static bool IsPdf(string? format) =>
        string.Equals(format?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase);

    private static string SanitizeFileToken(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '-');
        }
        return sb.ToString().Trim('-').ToLowerInvariant();
    }
}
