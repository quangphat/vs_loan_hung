using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace VS_LOAN.Core.Entity.Employee
{
    public class UserCreateModel
    {
        public UserCreateModel()
        {
            RoleId = 3;
            EmploymentStatus = "WORKING";
        }

        public DateTime? WorkDate { get; set; }
        public DateTime? LeaveDate { get; set; }
        public string EmploymentStatus { get; set; }
        public string AvatarUrl { get; set; }
        public string UserName { get; set; }
        public string Password { get; set; }
        public string PasswordConfirm { get; set; }
        public string Email { get; set; }
        public string FullName { get; set; }
        public string Phone { get; set; }
        public string ShbSaleUser { get; set; }
        public string ShbSaleCode { get; set; }
        public string ShbSaleName { get; set; }
        public int RoleId { get; set; }
        public int? CreatedBy { get; set; }
        public string Code { get; set; }
    }
}
