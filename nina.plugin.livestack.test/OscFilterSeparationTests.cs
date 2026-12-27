using Accord;
using Moq;
using NINA.Core.Model;
using NINA.Image.FileFormat;
using NINA.Image.FileFormat.FITS;
using NINA.Image.ImageAnalysis;
using NINA.Image.ImageData;
using NINA.Image.Interfaces;
using NINA.Plugin.Interfaces;
using NINA.Plugin.Livestack;
using NINA.Plugin.Livestack.Image;
using NINA.Plugin.Livestack.LivestackDockables;

namespace nina.plugin.livestack.test {
    [NonParallelizable]
    [Apartment(ApartmentState.STA)]
    public class OscFilterSeparationTests {
        private const int Size = 1000;
        private static readonly List<Point> field = AlignmentSafetyTests.CreateCatalog(40, 913);
        private SynchronizationContext? previous;

        [SetUp]
        public void SetUp() {
            previous = SynchronizationContext.Current;
        }

        [TearDown]
        public void TearDown() {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        [Test]
        public async Task EachFilterGetsItsOwnColorStacks() {
            await using CaptureTestContext host = CreateHost();
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(await Process(host, "Clear", 8000), Is.True);
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);

            Assert.That(Names(host), Is.EquivalentTo(new[] {
                "LExtreme_R_OSC", "LExtreme_G_OSC", "LExtreme_B_OSC", "LExtreme_RGB",
                "Clear_R_OSC", "Clear_G_OSC", "Clear_B_OSC", "Clear_RGB"
            }));
            foreach (string channel in new[] { "R_OSC", "G_OSC", "B_OSC" }) {
                AssertStack(Tab(host, "LExtreme_" + channel), 2, 1000);
                AssertStack(Tab(host, "Clear_" + channel), 1, 8000);
            }
            ColorCombinationTab narrowband = host.Dockable.Tabs.OfType<ColorCombinationTab>().Single(x => x.Filter == "LExtreme_RGB");
            Assert.That(new[] { narrowband.StackCountRed, narrowband.StackCountGreen, narrowband.StackCountBlue }, Is.All.EqualTo(2));
        }

        [Test]
        public async Task DisabledOptionCombinesAllFiltersAsBefore() {
            await using CaptureTestContext host = CreateHost();
            host.Plugin.SeparateOscStacksByFilter = false;
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(await Process(host, "Clear", 8000), Is.True);

            Assert.That(Names(host), Is.EquivalentTo(new[] { "R_OSC", "G_OSC", "B_OSC", "RGB" }));
            AssertStack(Tab(host, "R_OSC"), 2, 4500);
        }

        [TestCase("")]
        [TestCase("No_filter")]
        public async Task FramesWithoutFilterKeepThePlainNames(string filter) {
            await using CaptureTestContext host = CreateHost();
            Assert.That(await Process(host, filter, 1000), Is.True);
            Assert.That(await Process(host, filter, 1000), Is.True);

            Assert.That(Names(host), Is.EquivalentTo(new[] { "R_OSC", "G_OSC", "B_OSC", "RGB" }));
            Assert.That(Tab(host, "R_OSC").StackCount, Is.EqualTo(2));
        }

        [Test]
        public async Task ClosingAChannelOnlyRemovesTheStacksOfThatFilter() {
            await using CaptureTestContext host = CreateHost();
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(await Process(host, "Clear", 8000), Is.True);

            await host.Dockable.RemoveTabCommand.ExecuteAsync(Tab(host, "LExtreme_G_OSC"));

            Assert.That(Names(host), Is.EquivalentTo(new[] { "Clear_R_OSC", "Clear_G_OSC", "Clear_B_OSC", "Clear_RGB" }));
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(Tab(host, "LExtreme_R_OSC").StackCount, Is.EqualTo(1));
            Assert.That(Tab(host, "Clear_R_OSC").StackCount, Is.EqualTo(1));
        }

        [Test]
        public async Task AFrameOnlySavesAndPublishesTheStacksOfItsFilter() {
            await using CaptureTestContext host = CreateHost();
            host.Plugin.SaveStackedLights = true;
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            List<string> published = new();
            host.Broker.Setup(b => b.Publish(It.IsAny<IMessage>())).Returns(Task.CompletedTask).Callback<IMessage>(message => {
                if (message.Content is LiveStackBroadcastContent content) published.Add(content.Filter);
            });

            Assert.That(await Process(host, "Clear", 8000), Is.True);

            Assert.That(published, Is.EqualTo(new[] { "Clear_R_OSC", "Clear_G_OSC", "Clear_B_OSC", "Clear_RGB" }));
            Assert.That(Directory.GetFiles(Path.Combine(host.DirectoryPath, "stacks")).Select(Path.GetFileName), Is.EquivalentTo(new[] {
                "target-LExtreme_R_OSC.fits", "target-LExtreme_G_OSC.fits", "target-LExtreme_B_OSC.fits", "target-LExtreme_RGB.png",
                "target-Clear_R_OSC.fits", "target-Clear_G_OSC.fits", "target-Clear_B_OSC.fits", "target-Clear_RGB.png"
            }));
        }

        [Test]
        public async Task ACombinationAcrossFiltersIsUpdatedByEitherFilter() {
            await using CaptureTestContext host = CreateHost();
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(await Process(host, "Clear", 8000), Is.True);
            foreach (ColorCombinationTab automatic in host.Dockable.Tabs.OfType<ColorCombinationTab>().ToArray()) {
                await host.Dockable.RemoveTabCommand.ExecuteAsync(automatic);
            }
            ColorCombinationTab mixed = new(host.Profile.Object, Tab(host, "LExtreme_R_OSC"), Tab(host, "Clear_G_OSC"), Tab(host, "Clear_B_OSC"));
            host.Dockable.Tabs.Add(mixed);

            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(await Process(host, "Clear", 8000), Is.True);

            Assert.That(host.Dockable.Tabs.OfType<ColorCombinationTab>(), Is.EqualTo(new[] { mixed }));
            Assert.That(mixed.Filter, Is.EqualTo("RGB"));
            Assert.That(new[] { mixed.StackCountRed, mixed.StackCountGreen, mixed.StackCountBlue }, Is.All.EqualTo(2));
        }

        [Test]
        public async Task ColorCombinationWizardPreselectsChannelsOfOneFilter() {
            await using CaptureTestContext host = CreateHost();
            Assert.That(await Process(host, "LExtreme", 1000), Is.True);
            Assert.That(await Process(host, "Clear", 8000), Is.True);
            foreach (ColorCombinationTab automatic in host.Dockable.Tabs.OfType<ColorCombinationTab>().ToArray()) {
                await host.Dockable.RemoveTabCommand.ExecuteAsync(automatic);
            }

            ColorCombinationPrompt prompt = new(host.Dockable.Tabs);

            Assert.That(new[] { prompt.RedChannel.Filter, prompt.GreenChannel.Filter, prompt.BlueChannel.Filter },
                Is.EqualTo(new[] { "LExtreme_R_OSC", "LExtreme_G_OSC", "LExtreme_B_OSC" }));
        }

        private static CaptureTestContext CreateHost() {
            // Without a dispatcher loop the tab collection has to be used without a context. NUnit restores it after SetUp.
            SynchronizationContext.SetSynchronizationContext(null);
            CaptureTestContext host = new();
            host.StarDetection.Setup(detector => detector.CreateAnalysis()).Returns(Analysis);
            return host;
        }

        private static Task<bool> Process(CaptureTestContext host, string filter, ushort level) {
            float[] pixels = Enumerable.Repeat(level / (float)ushort.MaxValue, Size * Size).ToArray();
            Mock<IImageData> image = host.Image();
            image.Object.MetaData.FilterWheel.Filter = filter;
            image.SetupGet(i => i.Properties).Returns(new ImageProperties(Size, Size, 16, true, 100, 10));
            image.SetupGet(i => i.StarDetectionAnalysis).Returns(Analysis());
            image.Setup(i => i.SaveToDisk(It.IsAny<FileSaveInfo>(), It.IsAny<CancellationToken>(), It.IsAny<bool>(), It.IsAny<IList<ImagePattern>>())).ReturnsAsync(() => {
                string path = Path.Combine(host.DirectoryPath, Guid.NewGuid().ToString("N") + ".fits");
                CFitsioFITSExtendedWriter writer = new(path, pixels, Size, Size, CfitsioNative.COMPRESSION.NOCOMPRESS);
                writer.PopulateHeaderCards(image.Object.MetaData);
                writer.Close();
                return path;
            });
            return host.Dockable.ProcessImageAsync(image.Object, Guid.NewGuid(), CancellationToken.None);
        }

        private static StarDetectionAnalysis Analysis() {
            return new StarDetectionAnalysis {
                DetectedStars = field.Count, HFR = 3,
                StarList = field.Select(point => new DetectedStar {
                    Position = point, HFR = 3, MaxBrightness = 20000 + point.X * 10, Background = 500,
                    BoundingBox = new System.Drawing.Rectangle((int)point.X - 4, (int)point.Y - 4, 8, 8)
                }).ToList()
            };
        }

        private static IEnumerable<string> Names(CaptureTestContext host) => host.Dockable.Tabs.Select(tab => tab.Filter);

        private static LiveStackTab Tab(CaptureTestContext host, string filter) => host.Dockable.Tabs.OfType<LiveStackTab>().Single(tab => tab.Filter == filter);

        private static void AssertStack(LiveStackTab tab, int count, int level) {
            Assert.That(tab.StackCount, Is.EqualTo(count), tab.Filter);
            Assert.That(tab.Stack[Size * Size / 2 + Size / 2], Is.EqualTo(level / (float)ushort.MaxValue).Within(2f / ushort.MaxValue), tab.Filter);
        }
    }
}
