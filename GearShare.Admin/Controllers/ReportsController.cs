using GearShare.Admin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
namespace GearShare.Admin.Controllers;
[Authorize(Roles = "Admin,Manager")]
public sealed class ReportsController(ReportingService service) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? end.AddDays(-Math.Min(29, end.DayNumber));
        if (!ModelState.IsValid || !Valid(start,end)) return BadRequest("Choose a valid date range of at most 366 days.");
        return View(await service.BuildAsync(start,end,ct));
    }
    private static bool Valid(DateOnly from, DateOnly to) => to < DateOnly.MaxValue && from <= to && to.DayNumber - from.DayNumber <= 365;
    [HttpGet]
    public async Task<IActionResult> Export(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (!Request.Query.ContainsKey("from") || !Request.Query.ContainsKey("to") || !ModelState.IsValid || !Valid(from,to)) return BadRequest();
        var report = await service.BuildAsync(from,to,ct);
        var rows = new List<(string, string, decimal)> { ("Summary","Accepted USD payments",report.AcceptedPayments), ("Summary","Reconciliation attempts",report.ReconciliationCount) };
        rows.AddRange(report.Statuses.Select(x => ("Reservation status",x.Label,x.Value)));
        rows.AddRange(report.MonthlyPayments.Select(x => ("Monthly USD payments",x.Label,x.Value)));
        rows.AddRange(report.Equipment.Select(x => ("Picked-up units",x.Label,x.Value)));
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XElement TextCell(string value) => new(ns+"c",new XAttribute("t","inlineStr"),new XElement(ns+"is",new XElement(ns+"t",value)));
        var sheet = new XElement(ns+"worksheet",new XElement(ns+"sheetData",
            new XElement(ns+"row",TextCell("Metric"),TextCell("Label"),TextCell("Value")),
            rows.Select(r => new XElement(ns+"row",TextCell(r.Item1),TextCell(r.Item2),new XElement(ns+"c",new XElement(ns+"v",r.Item3.ToString(CultureInfo.InvariantCulture)))))));
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            void Add(string path,string content) { using var writer = new StreamWriter(zip.CreateEntry(path).Open()); writer.Write(content); }
            Add("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Add("_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Operations" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");
            Add("xl/worksheets/sheet1.xml",sheet.ToString(SaveOptions.DisableFormatting));
        }
        return File(output.ToArray(),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",$"gearshare-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");
    }
}
