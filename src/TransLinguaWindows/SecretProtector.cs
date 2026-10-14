using System;
using System.Runtime.InteropServices;
using System.Text;

namespace TransLinguaWindows;

internal static class SecretProtector
{
	private struct DataBlob
	{
		public int Length;

		public nint Data;
	}

	private const int UiForbidden = 1;

	[DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CryptProtectData(ref DataBlob source, string? description, nint entropy, nint reserved, nint prompt, int flags, out DataBlob destination);

	[DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CryptUnprotectData(ref DataBlob source, nint description, nint entropy, nint reserved, nint prompt, int flags, out DataBlob destination);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint data);

	public static string Protect(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "";
		}
		DataBlob source = ToBlob(Encoding.UTF8.GetBytes(value));
		try
		{
			if (!CryptProtectData(ref source, "MSTrans Windows secret", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var destination))
			{
				throw new InvalidOperationException("Windows không lưu được mã truy cập.");
			}
			try
			{
				string text = Convert.ToBase64String(FromBlob(destination));
				if (Unprotect(text) != value)
				{
					throw new InvalidOperationException("Windows không khôi phục được API key vừa mã hóa.");
				}
				return text;
			}
			finally
			{
				LocalFree(destination.Data);
			}
		}
		finally
		{
			Marshal.FreeHGlobal(source.Data);
		}
	}

	public static string Unprotect(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "";
		}
		try
		{
			DataBlob source = ToBlob(Convert.FromBase64String(value));
			try
			{
				if (!CryptUnprotectData(ref source, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var destination))
				{
					return "";
				}
				try
				{
					return Encoding.UTF8.GetString(FromBlob(destination));
				}
				finally
				{
					LocalFree(destination.Data);
				}
			}
			finally
			{
				Marshal.FreeHGlobal(source.Data);
			}
		}
		catch
		{
			return "";
		}
	}

	private static DataBlob ToBlob(byte[] bytes)
	{
		nint num = Marshal.AllocHGlobal(bytes.Length);
		Marshal.Copy(bytes, 0, num, bytes.Length);
		return new DataBlob
		{
			Length = bytes.Length,
			Data = num
		};
	}

	private static byte[] FromBlob(DataBlob blob)
	{
		byte[] array = new byte[blob.Length];
		Marshal.Copy(blob.Data, array, 0, blob.Length);
		return array;
	}
}
