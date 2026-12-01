using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using VS_LOAN.Core.Entity.Model;

namespace VS_LOAN.Core.Web.Helpers
{
    // Native XLSX: explicit text cells preserve phone/ID zeros and never execute formulas.
    public static class ShbFinanceReportExcel
    {
        private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

        public static byte[] Create(ShbFinanceReportModel model)
        {
            var sheets = new List<KeyValuePair<string, List<object[]>>>();
            sheets.Add(Sheet("Tong quan", new[] { "Chỉ tiêu", "Giá trị" }, new[] {
                new object[] { "Từ ngày tạo lead", Date(model.Filter.FromDate) },
                new object[] { "Đến hết ngày", Date(model.Filter.ToDate) },
                new object[] { "Trạng thái lọc", model.Filter.Status },
                new object[] { "Nhân viên lọc", model.Owners.FirstOrDefault(x => x.Id == model.Filter.OwnerUserId)?.Name },
                new object[] { "Sản phẩm lọc", model.Filter.ProductCode },
                new object[] { "Từ khóa", model.Filter.FreeText },
                new object[] { "Tổng lead", model.Summary.Total }, new object[] { "Chờ gửi", model.Summary.Draft },
                new object[] { "Đang xử lý", model.Summary.Processing }, new object[] { "Đã duyệt / giải ngân", model.Summary.Completed },
                new object[] { "Lỗi / từ chối / hủy / trùng", model.Summary.Failed },
                new object[] { "Tổng tiền vay đề xuất (VNĐ)", model.Summary.ProposedAmount },
                new object[] { "Lưu ý", "Số tiền là tiền vay đề xuất; không phải số tiền giải ngân thực tế." }
            }));
            sheets.Add(Sheet("Chi tiet lead", new[] { "Mã lead", "Mã đối tác", "Khách hàng", "CMND/CCCD", "Điện thoại", "Ngày sinh", "Giới tính", "Ngày cấp", "Nơi cấp", "Địa chỉ", "Tỉnh/thành", "Quận/huyện", "Tiền vay đề xuất (VNĐ)", "Kỳ hạn (tháng)", "Sản phẩm", "Dải điểm CIC", "Thu nhập", "Nhà mạng", "Người phụ trách", "Nhóm", "Trạng thái", "Trạng thái đối tác", "Lead ID SHB", "CRM ID", "App code", "Ghi chú sale", "Mã lỗi", "Thông báo lỗi", "Ngày tạo", "Cập nhật lần cuối" },
                model.Leads.Select(x => new object[] { x.LeadCode,x.TsLeadId,x.FullName,x.NationalId,x.PhoneNumber,x.DateOfBirth,x.Sex,x.IssueDate,x.IssuePlace,x.Address,x.ProvinceName,x.DistrictName,x.LoanAmtPropose,x.LoanTerm,x.ProductCode,x.ScoreRange,x.IncomeLevel,x.TelcoCode,x.OwnerUserName,x.OwnerTeamName,x.Status,x.ExternalStatus,x.PartnerLeadId,x.CrmId,x.AppCode,x.SaleNote,x.LastErrorCode,x.LastErrorMessage,x.CreatedAt.ToString("dd/MM/yyyy HH:mm:ss"),x.UpdatedAt.ToString("dd/MM/yyyy HH:mm:ss") })));
            sheets.Add(Groups("Theo trang thai", model.StatusGroups));
            sheets.Add(Sheet("Theo nhan vien", new[] { "Nhân viên", "Số lead", "Đã duyệt / giải ngân", "Tiền vay đề xuất (VNĐ)" }, model.SaleGroups.Select(x => new object[] { x.Name,x.Count,x.Completed,x.ProposedAmount })));
            sheets.Add(Groups("Theo san pham", model.ProductGroups));
            sheets.Add(Groups("Theo ngay", model.DailyGroups));
            using (var stream = new MemoryStream())
            {
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    var types = new XElement(ContentTypes + "Types",
                        new XElement(ContentTypes+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                        new XElement(ContentTypes+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),
                        Override("/xl/workbook.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
                        Override("/xl/styles.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"));
                    Write(archive,"_rels/.rels",new XElement(Package+"Relationships",Relationship("rId1",Rel+"officeDocument","xl/workbook.xml")));
                    var workbook = new XElement(Main+"workbook",new XAttribute(XNamespace.Xmlns+"r",Rel));
                    var sheetList = new XElement(Main+"sheets"); workbook.Add(sheetList);
                    var relationships = new XElement(Package+"Relationships");
                    for (var i=0;i<sheets.Count;i++)
                    {
                        var id = (i+1).ToString(CultureInfo.InvariantCulture);
                        sheetList.Add(new XElement(Main+"sheet",new XAttribute("name",sheets[i].Key),new XAttribute("sheetId",id),new XAttribute(Rel+"id","rId"+id)));
                        relationships.Add(Relationship("rId"+id,Rel+"worksheet","worksheets/sheet"+id+".xml"));
                        types.Add(Override("/xl/worksheets/sheet"+id+".xml","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"));
                        Write(archive,"xl/worksheets/sheet"+id+".xml",Worksheet(sheets[i].Value));
                    }
                    relationships.Add(Relationship("rIdStyles",Rel+"styles","styles.xml"));
                    Write(archive,"[Content_Types].xml",types);
                    Write(archive,"xl/workbook.xml",workbook);
                    Write(archive,"xl/_rels/workbook.xml.rels",relationships);
                    Write(archive,"xl/styles.xml",XElement.Parse(@"<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><fonts count='2'><font><sz val='11'/><name val='Calibri'/></font><font><b/><color rgb='FFFFFFFF'/><sz val='11'/><name val='Calibri'/></font></fonts><fills count='3'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill><fill><patternFill patternType='solid'><fgColor rgb='FF2463D4'/><bgColor indexed='64'/></patternFill></fill></fills><borders count='1'><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs><cellXfs count='3'><xf numFmtId='0' fontId='0' fillId='0' borderId='0' xfId='0'/><xf numFmtId='0' fontId='1' fillId='2' borderId='0' xfId='0' applyFont='1' applyFill='1'/><xf numFmtId='4' fontId='0' fillId='0' borderId='0' xfId='0' applyNumberFormat='1'/></cellXfs><cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>"));
                }
                return stream.ToArray();
            }
        }

        private static KeyValuePair<string,List<object[]>> Sheet(string name,string[] header,IEnumerable<object[]> rows)
        {
            var result = new List<object[]> { header.Cast<object>().ToArray() }; result.AddRange(rows);
            return new KeyValuePair<string,List<object[]>>(name,result);
        }
        private static KeyValuePair<string,List<object[]>> Groups(string name,IEnumerable<ShbFinanceReportGroup> groups)
        { return Sheet(name,new[] { "Nhóm", "Số lead", "Tiền vay đề xuất (VNĐ)" },groups.Select(x=>new object[] { x.Name,x.Count,x.ProposedAmount })); }
        private static string Date(DateTime? value) { return value.HasValue ? value.Value.ToString("dd/MM/yyyy") : "Tất cả"; }
        private static XElement Relationship(string id,XName type,string target)
        { return new XElement(Package+"Relationship",new XAttribute("Id",id),new XAttribute("Type",type.NamespaceName+"/"+type.LocalName),new XAttribute("Target",target)); }
        private static XElement Override(string part,string type)
        { return new XElement(ContentTypes+"Override",new XAttribute("PartName",part),new XAttribute("ContentType",type)); }
        private static XElement Worksheet(List<object[]> rows)
        {
            var sheet = new XElement(Main+"worksheet",
                new XElement(Main+"sheetViews",new XElement(Main+"sheetView",new XAttribute("workbookViewId",0),new XElement(Main+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),new XAttribute("activePane","bottomLeft"),new XAttribute("state","frozen")))),
                new XElement(Main+"cols",new XElement(Main+"col",new XAttribute("min",1),new XAttribute("max",rows[0].Length),new XAttribute("width",23),new XAttribute("customWidth",1))));
            var data = new XElement(Main+"sheetData");
            for (var r=0;r<rows.Count;r++)
            {
                var row = new XElement(Main+"row",new XAttribute("r",r+1));
                for (var c=0;c<rows[r].Length;c++)
                {
                    var value=rows[r][c]; var cell=new XElement(Main+"c",new XAttribute("r",Column(c+1)+(r+1)));
                    if (r==0) cell.SetAttributeValue("s",1);
                    if (value is decimal || value is int || value is long)
                    { if (value is decimal) cell.SetAttributeValue("s",2); cell.Add(new XElement(Main+"v",Convert.ToString(value,CultureInfo.InvariantCulture))); }
                    else
                    {
                        var text = Convert.ToString(value,CultureInfo.InvariantCulture) ?? "";
                        text = System.Text.RegularExpressions.Regex.Replace(text,@"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]","");
                        if (text.Length>32767) text=text.Substring(0,32767);
                        cell.SetAttributeValue("t","inlineStr"); cell.Add(new XElement(Main+"is",new XElement(Main+"t",new XAttribute(XNamespace.Xml+"space","preserve"),text)));
                    }
                    row.Add(cell);
                }
                data.Add(row);
            }
            sheet.Add(data,new XElement(Main+"autoFilter",new XAttribute("ref","A1:"+Column(rows[0].Length)+rows.Count)));
            return sheet;
        }
        private static string Column(int value) { var result=""; while(value>0) { value--; result=(char)('A'+value%26)+result; value/=26; } return result; }
        private static void Write(ZipArchive archive,string name,XElement root)
        { using(var writer=new StreamWriter(archive.CreateEntry(name).Open(),new UTF8Encoding(false))) new XDocument(new XDeclaration("1.0","utf-8","yes"),root).Save(writer); }
    }
}
