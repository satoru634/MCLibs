using System.IO;
using MCALib.Data;
using MCLibsTests.Helpers;
using MCToolsCommonLib.Common;

namespace MCLibsTests.MCALib.Data
{
    /// <summary>
    /// CacheInfo のテスト
    /// </summary>
    public class CacheInfoTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory();

        public void Dispose()
        {
            _temp.Dispose();
        }

        [Fact]
        public void Constructor_SchemaVersionIsZero()
        {
            Assert.Equal(0, new CacheInfo().SchemaVersion);
        }

        [Fact]
        public void Json_WriteThenRead_RoundTripsSchemaVersion()
        {
            string path = _temp.Combine("cache_info.json");

            CommonLib.WriteJson(path, new CacheInfo { SchemaVersion = 3 });

            Assert.Equal(3, CommonLib.ReadJson<CacheInfo>(path).SchemaVersion);
            Assert.Contains("\"SchemaVersion\": 3", File.ReadAllText(path));
        }
    }
}
