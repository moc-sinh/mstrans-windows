namespace TransLinguaWindows;

public sealed record Language(string Code, string Name)
{
	public override string ToString()
	{
		return Name;
	}
}
