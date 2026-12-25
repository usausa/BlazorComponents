namespace BlazorComponents;

public interface IFileSystemAccess
{
    Task<FileSaveResult> SaveAsync(string fileName, string contentType, byte[] bytes, CancellationToken cancellationToken = default);

    Task<FileSaveResult> SaveAsync(string fileName, string contentType, Stream stream, CancellationToken cancellationToken = default);

    Task<FileSaveResult> SaveAsync(string fileName, string contentType, Uri url, CancellationToken cancellationToken = default);
}
