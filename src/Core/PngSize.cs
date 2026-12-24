namespace PeglinModHub.Core
{
    /// <summary>Reads a PNG's size from its header, before anything is spent on unpacking it.</summary>
    public static class PngSize
    {
        private static readonly byte[] Start = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        public static bool TryRead(byte[] png, out int width, out int height)
        {
            width = height = 0;
            if (png == null || png.Length < 24) return false;
            for (int i = 0; i < Start.Length; i++)
            {
                if (png[i] != Start[i]) return false;
            }
            width = Number(png, 16);
            height = Number(png, 20);
            return width > 0 && height > 0;
        }

        private static int Number(byte[] b, int i) => (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
    }
}
