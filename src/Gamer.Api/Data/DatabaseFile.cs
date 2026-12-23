namespace Gamer.Api.Data;

public record DatabaseFile(string FullPath)
{
    public string Folder => Path.GetDirectoryName(FullPath)!;
}
