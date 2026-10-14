namespace TransLinguaWindows;
public static class SecretProtector
{
	public static string Protect(string value) => value;
	public static string Unprotect(string? value) => value ?? "";
}
public sealed class ShortcutBinding
{
	public static ShortcutBinding ReadDefault() => new ShortcutBinding();
	public static ShortcutBinding WriteDefault() => new ShortcutBinding();
	public static ShortcutBinding SmartDefault() => new ShortcutBinding();
	public static ShortcutBinding ConversationDefault() => new ShortcutBinding();
	public ShortcutBinding Clone() => new ShortcutBinding();
}
