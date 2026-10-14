namespace TransLinguaWindows;

internal sealed class WhatsAppContextAdapter : TransLinguaWindows.ChatContextAdapter
{
	protected override double OutgoingCenterThreshold => 0.62;

	protected override double IncomingCenterThreshold => 0.54;
}
