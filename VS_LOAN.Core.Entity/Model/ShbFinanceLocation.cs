using System.Collections.Generic;

namespace VS_LOAN.Core.Entity.Model
{
    public class ShbFinanceLocation
    {
        public int LocationType { get; set; }
        public string Code { get; set; }
        public string ParentCode { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public string DataType { get; set; }
        public string Region { get; set; }
    }

    public class ShbFinanceLocationResponse
    {
        public string ReturnCode { get; set; }
        public string ReturnMessage { get; set; }
        public List<ShbFinanceLocation> Result { get; set; }
    }
}
