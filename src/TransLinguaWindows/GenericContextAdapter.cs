namespace TransLinguaWindows;

internal sealed class GenericContextAdapter : TransLinguaWindows.ChatContextAdapter
{
	protected override double OutgoingCenterThreshold => 0.64;

	protected override double IncomingCenterThreshold => 0.52;
}
