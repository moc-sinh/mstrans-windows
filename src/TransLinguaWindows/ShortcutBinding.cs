using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace TransLinguaWindows;

public sealed class ShortcutBinding
{
	public bool Ctrl { get; set; } = true;

	public bool Alt { get; set; } = true;

	public bool Shift { get; set; }

	public bool Win { get; set; }

	public string MainKey { get; set; } = "T";

	public string Display
	{
		get
		{
			List<string> list = new List<string>();
			if (Ctrl)
			{
				list.Add("Ctrl");
			}
			if (Alt)
			{
				list.Add("Alt");
			}
			if (Shift)
			{
				list.Add("Shift");
			}
			if (Win)
			{
				list.Add("Win");
			}
			list.Add(Enum.TryParse<Key>(MainKey, ignoreCase: true, out var result) ? KeyLabel(result) : "Chọn phím");
			return string.Join(" + ", list);
		}
	}

	public static ShortcutBinding ReadDefault()
	{
		return new ShortcutBinding
		{
			MainKey = "T"
		};
	}

	public static ShortcutBinding WriteDefault()
	{
		return new ShortcutBinding
		{
			MainKey = "N"
		};
	}

	public static ShortcutBinding SmartDefault()
	{
		return new ShortcutBinding
		{
			MainKey = "Space"
		};
	}

	public static ShortcutBinding ConversationDefault()
	{
		return new ShortcutBinding
		{
			MainKey = "H"
		};
	}

	public ShortcutBinding Clone()
	{
		return new ShortcutBinding
		{
			Ctrl = Ctrl,
			Alt = Alt,
			Shift = Shift,
			Win = Win,
			MainKey = MainKey
		};
	}

	public bool TryGetNative(out uint modifiers, out uint virtualKey, out string error)
	{
		modifiers = 0u;
		virtualKey = 0u;
		error = "";
		if (!Enum.TryParse<Key>(MainKey, ignoreCase: true, out var result) || !IsAllowedKey(result))
		{
			error = "Chọn một chữ, số, phím F1–F12 hoặc dấu thông dụng.";
			return false;
		}
		if (result == Key.F12)
		{
			error = "Windows dành riêng F12 cho trình gỡ lỗi. Chọn F1–F11 hoặc phím khác.";
			return false;
		}
		if (!Ctrl && !Alt && !Win && (result < Key.F1 || result > Key.F11))
		{
			error = "F1–F11 có thể dùng riêng. Với chữ, số, Space hoặc dấu, chọn thêm Ctrl, Alt hoặc Win để tránh kích hoạt khi gõ.";
			return false;
		}
		bool flag = Ctrl && !Alt && !Win;
		if (flag)
		{
			bool flag2;
			switch (result)
			{
			case Key.A:
			case Key.C:
			case Key.V:
			case Key.X:
			case Key.Y:
			case Key.Z:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (flag)
		{
			error = "Tổ hợp này dành cho sao chép, dán hoặc sửa văn bản. Thêm Alt hoặc chọn phím khác.";
			return false;
		}
		virtualKey = (uint)KeyInterop.VirtualKeyFromKey(result);
		if (virtualKey == 0)
		{
			error = "Windows không nhận phím này làm phím tắt.";
			return false;
		}
		if (Alt)
		{
			modifiers |= 1u;
		}
		if (Ctrl)
		{
			modifiers |= 2u;
		}
		if (Shift)
		{
			modifiers |= 4u;
		}
		if (Win)
		{
			modifiers |= 8u;
		}
		modifiers |= 16384u;
		return true;
	}

	public static bool IsAllowedKey(Key key)
	{
		switch (key)
		{
		case Key.Space:
		case Key.D0:
		case Key.D1:
		case Key.D2:
		case Key.D3:
		case Key.D4:
		case Key.D5:
		case Key.D6:
		case Key.D7:
		case Key.D8:
		case Key.D9:
		case Key.A:
		case Key.B:
		case Key.C:
		case Key.D:
		case Key.E:
		case Key.F:
		case Key.G:
		case Key.H:
		case Key.I:
		case Key.J:
		case Key.K:
		case Key.L:
		case Key.M:
		case Key.N:
		case Key.O:
		case Key.P:
		case Key.Q:
		case Key.R:
		case Key.S:
		case Key.T:
		case Key.U:
		case Key.V:
		case Key.W:
		case Key.X:
		case Key.Y:
		case Key.Z:
		case Key.NumPad0:
		case Key.NumPad1:
		case Key.NumPad2:
		case Key.NumPad3:
		case Key.NumPad4:
		case Key.NumPad5:
		case Key.NumPad6:
		case Key.NumPad7:
		case Key.NumPad8:
		case Key.NumPad9:
		case Key.F1:
		case Key.F2:
		case Key.F3:
		case Key.F4:
		case Key.F5:
		case Key.F6:
		case Key.F7:
		case Key.F8:
		case Key.F9:
		case Key.F10:
		case Key.F11:
		case Key.F12:
		case Key.Oem1:
		case Key.OemPlus:
		case Key.OemComma:
		case Key.OemMinus:
		case Key.OemPeriod:
		case Key.Oem2:
		case Key.Oem3:
		case Key.Oem4:
		case Key.Oem5:
		case Key.Oem6:
		case Key.Oem7:
			return true;
		default:
			return false;
		}
	}

	public static string KeyLabel(Key key)
	{
		switch (key)
		{
		case Key.D0:
		case Key.D1:
		case Key.D2:
		case Key.D3:
		case Key.D4:
		case Key.D5:
		case Key.D6:
		case Key.D7:
		case Key.D8:
		case Key.D9:
			return ((int)(key - 34)).ToString();
		case Key.NumPad0:
		case Key.NumPad1:
		case Key.NumPad2:
		case Key.NumPad3:
		case Key.NumPad4:
		case Key.NumPad5:
		case Key.NumPad6:
		case Key.NumPad7:
		case Key.NumPad8:
		case Key.NumPad9:
			return "Num " + (int)(key - 74);
		case Key.OemPlus:
			return "+ / =";
		case Key.OemMinus:
			return "- / _";
		case Key.OemComma:
			return ", / <";
		case Key.OemPeriod:
			return ". / >";
		case Key.Oem2:
			return "/ / ?";
		case Key.Oem1:
			return "; / :";
		case Key.Oem7:
			return "' / \"";
		case Key.Oem4:
			return "[ / {";
		case Key.Oem6:
			return "] / }";
		case Key.Oem5:
			return "\\ / |";
		case Key.Oem3:
			return "` / ~";
		case Key.Space:
			return "Space";
		default:
			return key.ToString();
		}
	}
}
