using PdfSharpCore.Drawing;
using PdfSharpCore.Drawing.Layout;
using PdfSharpCore.Pdf;

var outputPath = Path.Combine("C:\\vietbank\\vs_loan_hung", "SHBFinance_API_Contract.pdf");

var document = new PdfDocument();
document.Info.Title = "SHB Finance API Contract";
document.Info.Subject = "Partner callback API contract";
document.Info.Author = "VietBank / SHB Finance";

var page1 = document.AddPage();
page1.Size = PdfSharpCore.PageSize.A4;
var gfx = XGraphics.FromPdfPage(page1);
var fontTitle = new XFont("Arial", 18, XFontStyle.Bold);
var fontBold = new XFont("Arial", 11, XFontStyle.Bold);
var fontNormal = new XFont("Arial", 10, XFontStyle.Regular);
var fontSmall = new XFont("Arial", 9, XFontStyle.Regular);

var left = 50d;
var top = 50d;
var width = page1.Width.Point - 100d;

gfx.DrawString("API Contract - SHB Finance Callback", fontTitle, XBrushes.Black, new XRect(left, top, width, 30), XStringFormats.TopLeft);

top += 45;

var blocks = new[]
{
    "Mục đích: API nhận callback trạng thái lead từ đối tác SHB Finance để cập nhật trạng thái và ghi chú cho lead CRM.",
    "Method: POST",
    "Base URL: http://crm.vietstargroup.vn:8080",
    "Endpoint: /SHBFinance/ReceiveCallback",
    "Content-Type: application/json",
    "Authorization: Không bắt buộc (không yêu cầu Bearer token)",
    "",
    "Request body bắt buộc: leadId, leadStatus",
    "Ghi chú: note được lưu vào lịch sử callback và hiển thị trên màn hình lead."
};

foreach (var line in blocks)
{
    if (string.IsNullOrEmpty(line))
    {
        top += 8;
        continue;
    }

    gfx.DrawString(line, fontNormal, XBrushes.Black, new XRect(left, top, width, 20), XStringFormats.TopLeft);
    top += 18;
}

var requestExample = new[]
{
    "{",
    "  \"leadId\": \"12345\",",
    "  \"leadStatus\": \"APPROVED\",",
    "  \"returnDate\": \"2026-11-13\",",
    "  \"note\": \"Lead đã được phê duyệt và tiến hành xử lý tiếp.\"",
    "}"
};

top += 10;
gfx.DrawString("Request sample:", fontBold, XBrushes.Black, new XRect(left, top, width, 20), XStringFormats.TopLeft);
top += 18;
foreach (var line in requestExample)
{
    gfx.DrawString(line, fontSmall, XBrushes.Black, new XRect(left, top, width, 14), XStringFormats.TopLeft);
    top += 14;
}

top += 12;
gfx.DrawString("Response sample (success):", fontBold, XBrushes.Black, new XRect(left, top, width, 20), XStringFormats.TopLeft);
top += 18;
var responseExample = new[]
{
    "{",
    "  \"status\": \"200\",",
    "  \"message\": \"Thành Công\",",
    "  \"timestamp\": \"2026-11-13T10:00:00.000+07:00\",",
    "  \"error\": null",
    "}"
};
foreach (var line in responseExample)
{
    gfx.DrawString(line, fontSmall, XBrushes.Black, new XRect(left, top, width, 14), XStringFormats.TopLeft);
    top += 14;
}

var page2 = document.AddPage();
page2.Size = PdfSharpCore.PageSize.A4;
gfx = XGraphics.FromPdfPage(page2);
left = 40d;
var rowHeight = 26d;
var headers = new[] { "Field", "Type", "Required", "Description" };
var colWidths = new[] { 120d, 100d, 80d, 260d };
var rows = new[]
{
    new[] { "leadId", "string", "Yes", "Mã lead từ đối tác; bắt buộc." },
    new[] { "leadStatus", "string", "Yes", "Trạng thái callback; ví dụ APPROVED, REJECTED, DUPLICATE, ERROR, PENDING." },
    new[] { "returnDate", "string", "No", "Ngày xử lý/điều chỉnh trạng thái (định dạng yyyy-MM-dd hoặc ISO datetime)." },
    new[] { "note", "string", "No", "Ghi chú cập nhật, lưu lịch sử callback và hiển thị trên UI." },
    new[] { "status", "string", "Response", "Mã trạng thái HTTP dạng chuỗi: 200 hoặc 400." },
    new[] { "message", "string", "Response", "Thông điệp kết quả: 'Thành Công' hoặc mô tả lỗi." },
    new[] { "timestamp", "string", "Response", "Thời gian trả về theo định dạng ISO 8601/offset." },
    new[] { "error", "object|null", "Response", "Thông tin lỗi chi tiết nếu request không hợp lệ." }
};

var y = 40d;
gfx.DrawString("Field detail table", fontTitle, XBrushes.Black, new XRect(left, y, 300, 25), XStringFormats.TopLeft);
y += 30;

var currentX = left;
for (var i = 0; i < headers.Length; i++)
{
    var cellWidth = colWidths[i];
    gfx.DrawRectangle(XPens.Black, XBrushes.LightGray, currentX, y, cellWidth, rowHeight);
    gfx.DrawString(headers[i], fontBold, XBrushes.Black, new XRect(currentX + 4, y + 5, cellWidth - 8, rowHeight - 6), XStringFormats.TopLeft);
    currentX += cellWidth;
}

y += rowHeight;
foreach (var row in rows)
{
    currentX = left;
    for (var i = 0; i < row.Length; i++)
    {
        var cellWidth = colWidths[i];
        gfx.DrawRectangle(XPens.Black, XBrushes.White, currentX, y, cellWidth, rowHeight);
        gfx.DrawString(row[i], fontNormal, XBrushes.Black, new XRect(currentX + 4, y + 5, cellWidth - 8, rowHeight - 6), XStringFormats.TopLeft);
        currentX += cellWidth;
    }
    y += rowHeight;
}

var footerY = 760d;
gfx.DrawString("Notes:", fontBold, XBrushes.Black, new XRect(left, footerY, 100, 20), XStringFormats.TopLeft);
footerY += 20;
var notes = new[]
{
    "- Không bắt buộc gửi Authorization header.",
    "- leadId và leadStatus là bắt buộc.",
    "- Nếu callback thành công, hệ thống sẽ lưu trạng thái và ghi chú vào lead tương ứng.",
    "- Ghi chú note sẽ được hiển thị trong phần lịch sử trạng thái của lead."
};
foreach (var note in notes)
{
    gfx.DrawString(note, fontSmall, XBrushes.Black, new XRect(left, footerY, 500, 20), XStringFormats.TopLeft);
    footerY += 18;
}

document.Save(outputPath);
Console.WriteLine($"PDF created: {outputPath}");
