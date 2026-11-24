using System;
using System.Collections.Generic;
using System.Text;

using Architecture.Core.Models;

namespace Architecture.Core.Services;

public interface IPatternKnowledgeService
{
    PatternInfo? GetPattern(string name);
    IReadOnlyList<PatternInfo> Search(string query);
}