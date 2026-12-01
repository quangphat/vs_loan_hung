using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Mvc.Razor;
using System.Web.Razor;
using System.Xml.Linq;
using Microsoft.CSharp;
using HttpClientService;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Web.Mvc;
using VS_LOAN.Core.Entity.Employee;
using VS_LOAN.Core.Entity.Model;
using VS_LOAN.Core.Repository;
using VS_LOAN.Core.Web.Controllers;
using VS_LOAN.Core.Web.Helpers;

public class ManagementRegressionTests : MarshalByRefObject
{
    private int passed;
    public static int Main(string[] args)
    {
        try
        {
            var setup = new AppDomainSetup { ApplicationBase = AppDomain.CurrentDomain.BaseDirectory, PrivateBinPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bin") };
            var domain = AppDomain.CreateDomain("Management tests",null,setup);
            var runner = (ManagementRegressionTests)domain.CreateInstanceAndUnwrap(typeof(ManagementRegressionTests).Assembly.FullName,typeof(ManagementRegressionTests).FullName);
            runner.Run(args[0],args.Length > 1 ? args[1] : null);
            AppDomain.Unload(domain);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    public void Run(string root,string database)
    {
        UnitChecks();
        RazorChecks(root);
        if (!string.IsNullOrEmpty(database)) DatabaseChecks(database).GetAwaiter().GetResult();
        Console.WriteLine("PASS: " + passed + " management regression checks.");
    }

    private void Check(bool condition,string message) { if (!condition) throw new Exception(message); passed++; }
    private static object Call(Type type,string name,params object[] args) { return type.GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args); }

    private void UnitChecks()
    {
        Check((string)Call(typeof(EmployeeController),"BuildUserName","Nguyễn Trường Nghĩa") == "NghiaNT","Vietnamese name conversion");
        Check((string)Call(typeof(EmployeeController),"BuildUserName","  ĐẶNG  THỊ ÁNH  ") == "AnhDT","Vietnamese accents and whitespace");
        Check((string)Call(typeof(EmployeeController),"BuildUserName","Nghĩa") == "Nghia","Single name conversion");
        Check((string)Call(typeof(EmployeeController),"BuildUserName","123 ---") == "","Names without letters");
        Check(new UserCreateModel().RoleId == 3,"Default Sale role");
        Check((bool)Call(typeof(SHBFinanceController),"IsValidScoreRange","500-600"),"CIC range accepted");
        foreach(var score in new[] { "600-500","500-500","-1-5","0-1001","a-b","99999999999999999999999-10" })
            Check(!(bool)Call(typeof(SHBFinanceController),"IsValidScoreRange",score),"Invalid CIC range: "+score);
        var date = new DateTime(2026,1,1);
        Check(Call(typeof(EmployeeController),"ValidateEmployeeInput","Nguyễn A","0901234567","a@example.com",(DateTime?)date,null,"WORKING") == null,"Valid employment input");
        Check(Call(typeof(EmployeeController),"ValidateEmployeeInput","Nguyễn A","bad","",(DateTime?)date,null,"WORKING") != null,"Invalid employee phone");
        Check(Call(typeof(EmployeeController),"ValidateEmployeeInput","Nguyễn A","","",(DateTime?)date,(DateTime?)date.AddDays(-1),"LEFT") != null,"Invalid leave chronology");
        Check(Call(typeof(EmployeeController),"ValidateEmployeeInput","Nguyễn A","","",(DateTime?)date,null,"LEFT") != null,"Missing resignation date");
        var creator = new Nhanvien { ID=3,Dien_Thoai="0564235943",ShbSaleUser="dong.nn8",ShbSaleCode="PSMBDG0006",ShbSaleName="Ngô Nha Đồng" };
        var inputLead = new ShbFinanceLeadRecord { CreatedBy=3,OwnerUserId=5,TsLeadId=999,Source="tampered",FullName="Khách kiểm thử",PhoneNumber="0901234567",NationalId="001234567890",LoanAmtPropose=1000000,Address="Địa chỉ",Province="01",District="001",ProductCode="CI01",SaleMobile="0900000000",SaleUser="admin",SaleCode="stale",SaleName="Admin" };
        var payload = (ShbFinanceLeadRequest)Call(typeof(SHBFinanceController),"ToApiRequest",inputLead,creator);
        Check((long)payload.GetType().GetProperty("TsLeadId").GetValue(payload,null) == 122026,"Fixed partner lead ID");
        Check((string)payload.GetType().GetProperty("Source").GetValue(payload,null) == "TS_SMB","Server-owned source");
        Check(payload.SaleMobile==creator.Dien_Thoai && payload.SaleUser==creator.ShbSaleUser && payload.SaleCode==creator.ShbSaleCode && payload.SaleName==creator.ShbSaleName,"Payload uses creator partner profile instead of stale lead or admin data");
        var handler = new CaptureLeadHandler();
        using(var http = new HttpClient(handler))
        using(var client = new ShbFinanceClient("https://partner.invalid/",http))
            client.SendQualityLeadAsync(payload,"test-token").GetAwaiter().GetResult();
        var posted = JObject.Parse(handler.Body);
        Check((string)posted["saleMobile"]=="0564235943" && (string)posted["saleUser"]=="dong.nn8" && (string)posted["saleCode"]=="PSMBDG0006" && (string)posted["saleName"]=="Ngô Nha Đồng","Actual HTTP body preserves camelCase sale fields, leading zero and Unicode");
        creator.Dien_Thoai="0907654321"; creator.ShbSaleUser=" new.sale "; creator.ShbSaleCode=" NEW123 "; creator.ShbSaleName=" Tên mới ";
        var refreshed = (ShbFinanceLeadRequest)Call(typeof(SHBFinanceController),"ToApiRequest",inputLead,creator);
        Check(refreshed.SaleMobile=="0907654321" && refreshed.SaleUser=="new.sale" && refreshed.SaleCode=="NEW123" && refreshed.SaleName=="Tên mới","Profile edits are reflected in the next request without recreating the lead");
        Check(Call(typeof(SHBFinanceController),"ValidatePartnerSale",new object[] { null })!=null,"Missing creator is rejected");
        foreach(var field in new[] { "Dien_Thoai","ShbSaleUser","ShbSaleCode","ShbSaleName" }) {
            var oldValue=typeof(Nhanvien).GetProperty(field).GetValue(creator,null);
            typeof(Nhanvien).GetProperty(field).SetValue(creator," ",null);
            Check(Call(typeof(SHBFinanceController),"ValidatePartnerSale",creator)!=null,"Incomplete partner profile rejected: "+field);
            typeof(Nhanvien).GetProperty(field).SetValue(creator,oldValue,null);
        }
        creator.Xoa=1;
        Check(Call(typeof(SHBFinanceController),"ValidatePartnerSale",creator)!=null,"Deleted creator is rejected");
        creator.Xoa=0;
        Check(Call(typeof(EmployeeController),"ValidateShbPartnerInput",null,null,null)==null,"Partner profile can be completed after employee creation");
        Check(Call(typeof(EmployeeController),"ValidateShbPartnerInput",new string('a',151),"code","name")!=null,"Partner username length validated");
        Check(Call(typeof(EmployeeController),"ValidateShbPartnerInput","user",new string('a',101),"name")!=null,"Partner sale code length validated");
        Check(Call(typeof(EmployeeController),"ValidateShbPartnerInput","user","code",new string('a',251))!=null,"Partner sale name length validated");
        foreach(var action in new[] { "CloneLead","DeleteDraftLead","SendToPartner" }) {
            var method=typeof(SHBFinanceController).GetMethod(action);
            Check(method.IsDefined(typeof(HttpPostAttribute),true) && method.IsDefined(typeof(ValidateAntiForgeryTokenAttribute),true),action+" requires POST and anti-forgery validation");
        }
        var report = new ShbFinanceReportModel(); report.Summary.Total=1; report.Summary.ProposedAmount=123456.75m;
        report.Leads.Add(new ShbFinanceLeadRecord { FullName="=HYPERLINK(\"bad\")",NationalId="001234567890",PhoneNumber="0901234567",LoanAmtPropose=123456.75m,CreatedAt=date,UpdatedAt=date,TsLeadId=122026 });
        ExcelChecks(ShbFinanceReportExcel.Create(report),1);
    }

    private void ExcelChecks(byte[] bytes,int leadCount)
    {
        XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using (var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read))
        {
            Check(zip.GetEntry("[Content_Types].xml") != null,"XLSX package content types");
            var docs=zip.Entries.Where(x=>x.FullName.EndsWith(".xml")||x.FullName.EndsWith(".rels")).Select(x=> { using(var input=x.Open()) return XDocument.Load(input); }).ToList();
            Check(docs.All(x=>x.Root!=null),"Every XLSX XML part parses");
            using(var input=zip.GetEntry("xl/workbook.xml").Open()) Check(XDocument.Load(input).Descendants(ns+"sheet").Count()==6,"Six report sheets");
            using(var input=zip.GetEntry("xl/worksheets/sheet2.xml").Open())
            {
                var doc=XDocument.Load(input);
                Check(doc.Descendants(ns+"row").Count()==leadCount+1,"Export includes all filtered rows");
                Check(!doc.Descendants(ns+"f").Any(),"User data never becomes Excel formulas");
                Check(doc.Descendants(ns+"c").Where(x=>((string)x.Attribute("r")).StartsWith("E")).All(x=>(string)x.Attribute("t")=="inlineStr"),"Phone cells preserve leading zeros");
            }
        }
    }

    private void RazorChecks(string root)
    {
        var names = new[] { "Employee/Login", "Employee/AddNew", "Employee/Edit", "Employee/Index", "Employee/_EmployeeForm", "Employee/UserProfile", "Home/Index", "Home/Branding", "SHBFinance/CreateLead", "SHBFinance/Leads", "SHBFinance/LeadDetail", "SHBFinance/Reports", "SHBFinance/_OverviewStats", "SHBFinance/_ReportLeadTable", "SHBFinance/_ReportBreakdowns", "Shared/_Layout", "Shared/_Menu", "Shared/_NavBar", "SFinance/Index" };
        var sources = new List<string>();
        using(var provider=new CSharpCodeProvider())
        {
            for(var i=0;i<names.Length;i++)
            {
                var path=Path.Combine(root,"VS_LOAN.Core.Web","Views",names[i]+".cshtml");
                var host=new MvcWebPageRazorHost("~/Views/"+names[i]+".cshtml",path);
                foreach(var ns in new[] { "System", "System.Linq", "System.Collections.Generic", "System.Web.Mvc", "System.Web.Mvc.Html", "System.Web.Routing", "System.Web.Optimization" }) host.NamespaceImports.Add(ns);
                GeneratorResults result;
                using(var reader=File.OpenText(path)) result=new RazorTemplateEngine(host).GenerateCode(reader,"View_"+i,"TestViews",path);
                Check(result.Success,names[i]+" Razor parse: "+string.Join("; ",result.ParserErrors.Select(x=>x.Message)));
                using(var text=new StringWriter()) { provider.GenerateCodeFromCompileUnit(result.GeneratedCode,text,new CodeGeneratorOptions()); sources.Add(text.ToString()); }
            }
            var parameters=new CompilerParameters { GenerateInMemory=true, CompilerOptions="/langversion:5" };
            foreach(var path in Directory.GetFiles(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bin"),"*.dll"))
            { if (File.Exists(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),Path.GetFileName(path)))) continue; try { AssemblyName.GetAssemblyName(path); parameters.ReferencedAssemblies.Add(path); } catch(BadImageFormatException) {} }
            foreach(var name in new[] { "System.dll", "System.Core.dll", "System.Web.dll", "System.Web.Extensions.dll", "System.Xml.dll", "Microsoft.CSharp.dll", "System.Data.dll", "System.ComponentModel.DataAnnotations.dll" }) parameters.ReferencedAssemblies.Add(name);
            var compiled=provider.CompileAssemblyFromSource(parameters,sources.ToArray());
            var errors=compiled.Errors.Cast<CompilerError>().Where(x=>!x.IsWarning).Select(x=>x.ToString()).ToArray();
            Check(errors.Length==0,"MVC view compilation: "+string.Join(Environment.NewLine,errors));
        }
    }

    private async Task DatabaseChecks(string database)
    {
        var employees=new EmployeeRepository();
        Check(await employees.SuggestUserName("NghiaNT") == "NghiaNT3","Username collisions across organizations and deleted users");
        DowngradeManagedProcedure(database, true);
        var tasks=Enumerable.Range(0,8).Select(async i=> {
            var employee=new UserCreateModel { UserName="NghiaNT",FullName="Nguyễn Trường Nghĩa",Code="CONCURRENT"+i,Password="test-hash",Phone="0901234567",Email="",WorkDate=new DateTime(2026,1,1),CreatedBy=1,ShbSaleUser="partner"+i,ShbSaleCode="SALE"+i,ShbSaleName="Tên đối tác "+i };
            var id=await new EmployeeRepository().Create(employee); return new KeyValuePair<int,string>(id,employee.UserName);
        });
        var created=await Task.WhenAll(tasks);
        Check(ManagedProcedureSupportsPartner(database,"sp_Employee_CreateManaged"),"Employee create repairs a legacy procedure before passing partner parameters");
        Check(created.Select(x=>x.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count()==8,"Concurrent creates allocate unique usernames");
        Check(created.Select(x=>x.Value).OrderBy(x=>x).SequenceEqual(Enumerable.Range(3,8).Select(x=>"NghiaNT"+x).OrderBy(x=>x)),"Numeric suffix allocation without gaps");
        var idToUpdate=created[0].Key;
        var originalEmployee=await employees.GetByIdAsync(idToUpdate);
        Check(originalEmployee.ShbSaleUser=="partner0" && originalEmployee.ShbSaleCode=="SALE0" && originalEmployee.ShbSaleName=="Tên đối tác 0","Partner profile persists on employee creation");
        DowngradeManagedProcedure(database, false);
        Check(await employees.Update(new EmployeeEditModel { Id=idToUpdate,FullName="Đã cập nhật",Phone="0564235943",Email="",RoleId=3,UpdatedBy=1,WorkDate=new DateTime(2026,1,1),LeaveDate=new DateTime(2026,11,1),EmploymentStatus="LEFT",AvatarUrl="/Content/images/employees/test.png",ShbSaleUser="dong.nn8",ShbSaleCode="PSMBDG0006",ShbSaleName="Ngô Nha Đồng" }),"Employee update succeeds");
        Check(ManagedProcedureSupportsPartner(database,"sp_Employee_UpdateManaged"),"Employee update repairs a legacy procedure after application startup");
        var updated=await employees.GetByIdAsync(idToUpdate);
        Check(updated.LeaveDate == new DateTime(2026,11,1) && updated.EmploymentStatus=="LEFT" && updated.AvatarUrl.EndsWith("test.png"),"Employment data and avatar persist");
        Check(updated.Dien_Thoai=="0564235943" && updated.ShbSaleUser=="dong.nn8" && updated.ShbSaleCode=="PSMBDG0006" && updated.ShbSaleName=="Ngô Nha Đồng","Partner profile persists on employee update and shares employee phone");
        var listed=await employees.Gets(new DateTime(1753,1,1),new DateTime(9999,12,31),0,"CONCURRENT",1,10,1,1);
        Check(listed.Count==8 && listed[0].TotalRecord==8,"Employee list uses all dates and searches employee code");

        var repository=new ShbFinanceRepository();
        var all=await repository.GetReportAsync(true,"",new ShbFinanceReportFilter());
        Check(all.Summary.Total==25 && all.Leads.Count==10 && all.TotalPages==3,"Report totals and server pagination");
        Check(all.StatusGroups.Sum(x=>x.Count)==25 && all.SaleGroups.Sum(x=>x.Count)==25,"Report breakdowns reconcile");
        var sales=await repository.GetReportAsync(false,"3",new ShbFinanceReportFilter());
        Check(sales.Summary.Total==20 && sales.Leads.All(x=>x.OwnerUserId==3),"Sale scope enforced");
        var outside=await repository.GetReportAsync(false,"3",new ShbFinanceReportFilter { OwnerUserId=5 });
        Check(outside.Summary.Total==0,"Owner filter cannot broaden scope");
        var dated=await repository.GetReportAsync(true,"",new ShbFinanceReportFilter { FromDate=new DateTime(2026,11,1),ToDate=new DateTime(2026,11,1),Status="DRAFT" });
        Check(dated.Summary.Total==10,"Date end is inclusive and combines with status");
        var last=await repository.GetReportAsync(false,"3",new ShbFinanceReportFilter { Page=999 });
        Check(last.Filter.Page==2 && last.Leads.Count==10,"Out-of-range report page is clamped");
        var exported=await repository.GetReportAsync(false,"3",new ShbFinanceReportFilter(),true);
        Check(exported.Leads.Count==20 && exported.Leads.Sum(x=>x.LoanAmtPropose)==exported.Summary.ProposedAmount,"Export matches scoped totals across pages");
        ExcelChecks(ShbFinanceReportExcel.Create(exported),20);
        var dashboard=await repository.GetDashboardAsync(false,"3",1,1,1);
        Check(dashboard.Logs.Count==10 && dashboard.LogTotal==15,"Dashboard log pagination");
        Check(dashboard.Notes.Count==10 && dashboard.NoteTotal==15,"Dashboard note pagination");
        Check(dashboard.Notes.Select(x=>x.Id).SequenceEqual(dashboard.Notes.Select(x=>x.Id).OrderByDescending(x=>x)),"Newest notes first with deterministic ties");
        Check(!await repository.AddLeadNoteAsync(25,"Unauthorized",3,"Sale",false,"3"),"Notes cannot be written outside owner scope");
        Check(await repository.AddLeadNoteAsync(1,"Ghi chú kiểm thử",3,"Sale",false,"3"),"Scoped lead note saved");
        var newest=await repository.GetDashboardAsync(false,"3",999,999,999);
        Check(newest.LogPage==2 && newest.Logs.Count==5 && newest.NotePage==2 && newest.Notes.Count==6,"Independent dashboard pages clamp correctly");
        await LeadLifecycleChecks(repository);
    }

    private static void DowngradeManagedProcedure(string database, bool create)
    {
        using(var connection=new SqlConnection("Server=localhost;Database="+database+";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5"))
        using(var command=connection.CreateCommand())
        {
            // Reproduce an older deployment overwriting shared procedure signatures without partner parameters.
            command.CommandText=create
                ? @"CREATE OR ALTER PROCEDURE dbo.sp_Employee_CreateManaged
                    @id INT OUTPUT,@userName NVARCHAR(50) OUTPUT,@baseUserName NVARCHAR(40),
                    @code VARCHAR(50),@password VARCHAR(50),@fullName NVARCHAR(100),@phone VARCHAR(50),
                    @email VARCHAR(50),@roleId INT,@createdby INT,@workDate DATE,@leaveDate DATE,
                    @employmentStatus VARCHAR(20),@avatarUrl NVARCHAR(500)
                    AS BEGIN THROW 50005,'Stale create procedure was not upgraded.',1; END"
                : @"CREATE OR ALTER PROCEDURE dbo.sp_Employee_UpdateManaged
                    @id INT,@fullName NVARCHAR(100),@phone VARCHAR(50),@email VARCHAR(50),@roleId INT,
                    @updatedby INT,@workDate DATE,@leaveDate DATE,@employmentStatus VARCHAR(20),@avatarUrl NVARCHAR(500)
                    AS BEGIN THROW 50005,'Stale update procedure was not upgraded.',1; END";
            connection.Open(); command.ExecuteNonQuery();
        }
    }

    private static bool ManagedProcedureSupportsPartner(string database,string procedure)
    {
        using(var connection=new SqlConnection("Server=localhost;Database="+database+";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5"))
        using(var command=connection.CreateCommand())
        {
            command.CommandText="SELECT COUNT(*) FROM sys.parameters WHERE object_id=OBJECT_ID(@procedure) AND name IN (N'@shbSaleUser',N'@shbSaleCode',N'@shbSaleName')";
            command.Parameters.AddWithValue("@procedure","dbo."+procedure);
            connection.Open(); return (int)command.ExecuteScalar()==3;
        }
    }

    private async Task LeadLifecycleChecks(ShbFinanceRepository repository)
    {
        Check(await repository.CloneLeadAsync(25,false,"3",3,"Sale")==0,"Cannot clone a lead outside owner scope");
        Check(!await repository.DeleteDraftLeadAsync(1,false,"5"),"Cannot delete another sale's draft");
        Check(!await repository.DeleteDraftLeadAsync(11,true,""),"Cannot delete an approved lead even as admin");
        await repository.UpdateLeadAfterSendAsync(11,"APPROVED","APPROVED","123456","old-code","old-error","crm","app",1);
        var original=await repository.GetLeadAsync(11,true,"");
        var cloneId=await repository.CloneLeadAsync(11,false,"3",1,"Admin cloning sale lead");
        var clone=await repository.GetLeadAsync(cloneId,true,"");
        Check(clone!=null && clone.Id!=original.Id && clone.LeadCode!=original.LeadCode && clone.Status=="DRAFT","Clone receives a new identity and business code and returns to draft");
        Check(clone.OwnerUserId==original.OwnerUserId && clone.CreatedBy==original.CreatedBy,"Cloning by an admin preserves original sale and creator");
        var excluded=new HashSet<string>(new[] { "Id","LeadCode","Status","ExternalStatus","PartnerLeadId","LatestNote","CrmId","AppCode","LastErrorCode","LastErrorMessage","LastApiAt","CreatedAt","UpdatedAt" });
        foreach(var property in typeof(ShbFinanceLeadRecord).GetProperties().Where(p=>!excluded.Contains(p.Name)))
            Check(object.Equals(property.GetValue(clone,null),property.GetValue(original,null)),"Clone preserves "+property.Name);
        Check(string.IsNullOrEmpty(clone.PartnerLeadId) && string.IsNullOrEmpty(clone.ExternalStatus) && string.IsNullOrEmpty(clone.CrmId) && string.IsNullOrEmpty(clone.AppCode) && string.IsNullOrEmpty(clone.LastErrorCode) && string.IsNullOrEmpty(clone.LastErrorMessage) && clone.LastApiAt==null,"Clone clears partner IDs, errors and prior send state");
        var history=await repository.GetLeadHistoryAsync(cloneId);
        Check(history.Count==1 && history[0].CreatedBy==1 && history[0].Note.Contains(original.LeadCode),"Clone records source lead and actor in fresh history");
        var duplicateIds=await Task.WhenAll(Enumerable.Range(0,4).Select(i=>new ShbFinanceRepository().CloneLeadAsync(11,true,"",1,"Admin")));
        var codes=await Task.WhenAll(duplicateIds.Select(id=>repository.GetLeadAsync(id,true,"")));
        Check(codes.Select(x=>x.LeadCode).Distinct().Count()==4,"Concurrent clones receive unique codes");
        var claims=await Task.WhenAll(Enumerable.Range(0,3).Select(i=>new ShbFinanceRepository().BeginLeadSendAsync(clone,1)));
        Check(claims.Count(x=>x)==1,"Only one concurrent send can claim a draft");
        Check(!await repository.DeleteDraftLeadAsync(cloneId,true,""),"Draft claimed for sending cannot be deleted");
        var persisted=await repository.GetLeadAsync(cloneId,true,"");
        Check(persisted.Status=="SENDING","Sending state is persisted before contacting partner");
        Check(!await repository.BeginLeadSendAsync(original,1),"Completed leads cannot be sent again");
        var deleteId=duplicateIds[0];
        Check(await repository.DeleteDraftLeadAsync(deleteId,false,"3"),"Owner-scoped draft deletion succeeds");
        Check(await repository.GetLeadAsync(deleteId,true,"")==null && (await repository.GetLeadHistoryAsync(deleteId)).Count==0,"Draft deletion removes its dependent history");
        Check(!await repository.DeleteDraftLeadAsync(deleteId,true,""),"Repeated deletion fails without affecting other leads");
        Check(await repository.GetLeadAsync(11,true,"")!=null,"Source lead survives clone deletion");
        var raceId=duplicateIds[1];
        var raceLead=await repository.GetLeadAsync(raceId,true,"");
        var sending=new ShbFinanceRepository().BeginLeadSendAsync(raceLead,1);
        var deleting=new ShbFinanceRepository().DeleteDraftLeadAsync(raceId,true,"");
        await Task.WhenAll(sending,deleting);
        Check(sending.Result!=deleting.Result,"Concurrent send and deletion cannot both succeed");
        var externalCloneId=await repository.CloneLeadAsync(25,true,"",1,"Admin");
        Check(externalCloneId>0 && await repository.DeleteDraftLeadAsync(externalCloneId,true,""),"Admin can clone and delete drafts across owner scopes");
    }

    private sealed class CaptureLeadHandler : HttpMessageHandler
    {
        public string Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Body=await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent("{\"status\":\"200\",\"data\":{\"leadId\":\"123456\",\"leadStatus\":\"UPLOADED\"}}") };
        }
    }
}
