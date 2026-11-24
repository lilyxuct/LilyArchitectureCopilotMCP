using System;
using System.Collections.Generic;
using System.Text;

namespace Architecture.Core.Models
{
    public class PatternInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        public List<string> Benefits { get; set; } = [];
        public List<string> Tradeoffs { get; set; } = [];
    }
}
