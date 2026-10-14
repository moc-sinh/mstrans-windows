using System.Collections.Generic;

namespace TransLinguaWindows;

public sealed record MeaningCheckResult(bool Ok, IReadOnlyList<string> Issues, string BackTranslation);
