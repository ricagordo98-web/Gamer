namespace Gamer.Ui.Services;

public interface IFileSaver
{
    Task SaveAsync(string fileName, byte[] content);
}
