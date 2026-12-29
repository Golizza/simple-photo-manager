namespace SimplePhotoManager.SharedKernel;

public interface IMetadataReader
{
    PhotoMetadata Read(Stream stream, string fileName);
}
