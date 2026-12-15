namespace Stadium.Services
{
    // Event images -> Controllers/Data/uploads/events (served by EventsController.Image)
    // Branding images -> wwwroot/uploads/branding (public)
    public class FileStorage
    {
        public const long MaxImageSize = 3 * 1024 * 1024;
        public static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        private readonly string _eventFolder;
        private readonly string _brandingFolder;

        public FileStorage(IWebHostEnvironment env)
        {
            _eventFolder = Path.Combine(env.ContentRootPath, "Controllers", "Data", "uploads", "events");
            _brandingFolder = Path.Combine(env.WebRootPath, "uploads", "branding");
            Directory.CreateDirectory(_eventFolder);
            Directory.CreateDirectory(_brandingFolder);
        }

        public static string Accept => string.Join(",", ImageExtensions);

        public string? ValidateImage(IFormFile file)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (file.Length == 0) return "The image is empty.";
            if (!ImageExtensions.Contains(ext)) return "Use a JPG, PNG or WEBP image.";
            if (file.Length > MaxImageSize) return "The image is larger than 3 MB.";
            return null;
        }

        public async Task<string> SaveEventImageAsync(IFormFile file)
        {
            var name = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
            using (var stream = new FileStream(Path.Combine(_eventFolder, name), FileMode.Create))
                await file.CopyToAsync(stream);
            return name;
        }

        public string EventImagePath(string fileName) => Path.Combine(_eventFolder, Path.GetFileName(fileName));

        public void DeleteEventImage(string? fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return;
            var path = EventImagePath(fileName);
            if (File.Exists(path)) File.Delete(path);
        }

        public async Task<string> SaveBrandingAsync(IFormFile file, string slot)
        {
            var name = $"{slot}-{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
            using (var stream = new FileStream(Path.Combine(_brandingFolder, name), FileMode.Create))
                await file.CopyToAsync(stream);
            return "/uploads/branding/" + name;
        }

        public void DeleteBranding(string? url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("/uploads/branding/")) return;
            var path = Path.Combine(_brandingFolder, Path.GetFileName(url));
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
