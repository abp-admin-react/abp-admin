namespace AbpAdmin.Blobs;

public class AbpAdminBlobStorageOptions
{
    public const string SectionName = "Blob";

    public string Provider { get; set; } = "Database";

    public FileSystemBlobOptions FileSystem { get; set; } = new();

    public AliyunBlobOptions Aliyun { get; set; } = new();

    public AwsBlobOptions Aws { get; set; } = new();

    public MinioBlobOptions Minio { get; set; } = new();
}

public class FileSystemBlobOptions
{
    public string BasePath { get; set; } = "App_Data/blobs";

    public bool AppendContainerNameToBasePath { get; set; } = true;
}

public class AliyunBlobOptions
{
    public string AccessKeyId { get; set; } = string.Empty;

    public string AccessKeySecret { get; set; } = string.Empty;

    public string Endpoint { get; set; } = string.Empty;

    public string ContainerName { get; set; } = string.Empty;

    public bool CreateContainerIfNotExists { get; set; }
}

public class AwsBlobOptions
{
    public string AccessKeyId { get; set; } = string.Empty;

    public string SecretAccessKey { get; set; } = string.Empty;

    public string Region { get; set; } = string.Empty;

    public string ServiceURL { get; set; } = string.Empty;

    public string ContainerName { get; set; } = string.Empty;

    public bool CreateContainerIfNotExists { get; set; }

    public bool UseCredentials { get; set; } = true;
}

public class MinioBlobOptions
{
    public string EndPoint { get; set; } = string.Empty;

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string BucketName { get; set; } = string.Empty;

    public bool WithSSL { get; set; }

    public bool CreateBucketIfNotExists { get; set; }
}
