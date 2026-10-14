namespace TransLinguaWindows;

internal sealed class ZaloContextAdapter : TransLinguaWindows.ChatContextAdapter
{
	protected override double OutgoingCenterThreshold => 0.61;

	protected override double IncomingCenterThreshold => 0.55;
}
