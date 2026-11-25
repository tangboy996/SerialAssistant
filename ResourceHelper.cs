using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Windows.Media.Imaging;

namespace SerialAssistant
{
    /// <summary>按程序集自身的 .g.resources 读取内嵌图片。</summary>
    public static class ResourceHelper
    {
        public static BitmapFrame LoadImage(string relativePath)
        {
            byte[] bytes = ReadResourceBytes(relativePath);
            if (bytes == null) return null;

            using (MemoryStream stream = new MemoryStream(bytes))
            {
                BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0) return null;
                BitmapFrame frame = decoder.Frames[0];
                frame.Freeze();
                return frame;
            }
        }

        public static byte[] ReadResourceBytes(string relativePath)
        {
            Assembly asm = typeof(ResourceHelper).Assembly;
            string resourceName = asm.GetName().Name + ".g.resources";

            using (Stream manifest = asm.GetManifestResourceStream(resourceName))
            {
                if (manifest == null) return null;
                using (ResourceReader reader = new ResourceReader(manifest))
                {
                    foreach (DictionaryEntry entry in reader)
                    {
                        string key = entry.Key as string;
                        if (key == null) continue;
                        if (!string.Equals(key, relativePath, StringComparison.OrdinalIgnoreCase)) continue;

                        Stream value = entry.Value as Stream;
                        if (value == null) continue;

                        using (value)
                        {
                            MemoryStream dest = new MemoryStream();
                            value.CopyTo(dest);
                            return dest.ToArray();
                        }
                    }
                }
            }
            return null;
        }
    }
}
