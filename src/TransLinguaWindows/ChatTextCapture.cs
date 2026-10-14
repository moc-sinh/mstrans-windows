namespace TransLinguaWindows;

public sealed record ChatTextCapture(ChatWindowInfo Chat, string Text, string SurfaceText, PixelRect Bounds, ChatTextRole Role, ChatTextOrigin Origin, string ElementFingerprint)
{
	public bool ReplacementVerified { get; init; } = true;

	public bool IsOutgoing => Role == ChatTextRole.Outgoing;

	public bool CanReplace
	{
		get
		{
			bool flag = ReplacementVerified && IsOutgoing;
			if (flag)
			{
				flag = (uint)Origin <= 1u;
			}
			return flag;
		}
	}

	public string Direction
	{
		get
		{
			if (!IsOutgoing)
			{
				return "incoming";
			}
			return "outgoing";
		}
	}
}
