using System.Threading;
using System.Threading.Tasks;

namespace TransLinguaWindows;

public interface IQuickInsertService
{
	Task<QuickInsertResult> TryReplaceAsync(ChatTextCapture capture, string replacement, CancellationToken token);
}
