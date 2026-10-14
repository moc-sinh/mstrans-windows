namespace TransLinguaWindows;

public sealed record ChatWindowInfo(nint Handle, uint WindowProcessId, uint ChatProcessId, string AppId, string Label, PixelRect Bounds, PixelRect WorkArea, double Scale);
