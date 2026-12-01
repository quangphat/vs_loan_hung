using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace VS_LOAN.Core.Entity.Employee
{
    public class Nhanvien : BaseSqlEntity
    {
        public int ID { get; set; }
        public int OrgId { get; set; }
        public string Ten_Dang_Nhap { get; set; }
        public string Ma { get; set; }
        public string Mat_Khau { get; set; }
        public string Ho_Ten { get; set; }
        public string Dien_Thoai { get; set; }
        public string ShbSaleUser { get; set; }
        public string ShbSaleCode { get; set; }
        public string ShbSaleName { get; set; }
        public string Email { get; set; }
        public int RoleId { get; set; }
        public int ProvinceId { get; set; }
        public int DistrictId { get; set; }
        public bool IsDeleted { get; set; }
        public int Xoa { get; set; }
        public DateTime? WorkDate { get; set; }
        public DateTime? LeaveDate { get; set; }
        public string EmploymentStatus { get; set; }
        public string AvatarUrl { get; set; }
    }
}
