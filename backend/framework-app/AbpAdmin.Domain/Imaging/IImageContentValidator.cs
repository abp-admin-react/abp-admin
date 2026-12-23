using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace AbpAdmin.Imaging;

public interface IImageContentValidator
{
    Task ValidateAsync(Stream stream, string extension, IReadOnlyList<string> allowedExtensions);
}
