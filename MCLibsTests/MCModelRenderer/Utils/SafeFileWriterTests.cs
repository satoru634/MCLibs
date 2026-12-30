using System.IO;
using MCLibsTests.Helpers;
using MCModelRenderer.Utils;

namespace MCLibsTests.MCModelRenderer.Utils
{
    public class SafeFileWriterTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        [Fact]
        public void Write_CreatesFolderAndReplacesFile()
        {
            string path = _temp.Combine("a", "b.bin");

            SafeFileWriter.Write(path, [1, 2, 3]);
            SafeFileWriter.Write(path, [4]);

            Assert.Equal([4], File.ReadAllBytes(path));
            Assert.Equal([path], Directory.GetFiles(_temp.Combine("a")));
        }

        [Fact]
        public void Write_FileStaysInUse_ThrowsAfterRetries()
        {
            string path = _temp.WriteText("old", "b.bin");
            using var used = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            int retries = 0;
            void OnRetrying(string file) => retries += (file == path) ? 1 : 0;
            SafeFileWriter.Retrying += OnRetrying;
            try
            {
                Assert.Throws<IOException>(() => SafeFileWriter.Write(path, [1]));
            }
            finally
            {
                SafeFileWriter.Retrying -= OnRetrying;
            }

            Assert.Equal(SafeFileWriter.Attempts - 1, retries);
            Assert.Equal("old", File.ReadAllText(path));
        }
    }
}
