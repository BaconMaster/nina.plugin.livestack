using NINA.Plugin.Livestack.LivestackDockables;
using NINA.Plugin.Livestack.Replay;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace nina.plugin.livestack.test {
    /// <summary>Test branch only. Runs the practice frames through the replay host with N.I.N.A.'s own file reader and star detection.</summary>
    [NonParallelizable]
    [Apartment(ApartmentState.STA)]
    public class PracticeFramesTests {
        [Test]
        public void PracticeFramesMakeOneColorSetPerFilter() {
            string frames = Environment.GetEnvironmentVariable("PRACTICE_FRAMES")!;
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            Exception? failure = null;
            DispatcherFrame loop = new();
            async void Run() {
                try {
                    await using ReplayViewModel model = new() { SensorMode = "RGGB" };
                    await model.AddPathsAsync(new[] { frames });
                    await model.PlayCommand.ExecuteAsync(null);
                    foreach (IStackTab tab in model.Host.Dockable.Tabs) {
                        TestContext.WriteLine($"TAB {tab.Target} - {tab.Filter} count={(tab as LiveStackTab)?.StackCount ?? ((ColorCombinationTab)tab).StackCountRed} median={(tab as LiveStackTab)?.Stack.Order().ElementAt(400000) * 65535}");
                        await (tab is LiveStackTab mono ? mono.Refresh(default) : ((ColorCombinationTab)tab).Refresh(default));
                        PngBitmapEncoder png = new();
                        png.Frames.Add(BitmapFrame.Create(tab.StackImage));
                        using FileStream file = File.Create(Path.Combine(frames, tab.Filter + ".png"));
                        png.Save(file);
                    }
                    Assert.That(model.Files.All(x => x.Result == "Accepted"), Is.True, string.Join("\n", model.Log));
                    Assert.That(model.Host.Dockable.Tabs.Select(x => x.Filter), Is.EquivalentTo(new[] {
                        "L-eNhance_R_OSC", "L-eNhance_G_OSC", "L-eNhance_B_OSC", "L-eNhance_RGB", "None_R_OSC", "None_G_OSC", "None_B_OSC", "None_RGB" }));
                    Assert.That(model.Host.Dockable.Tabs.OfType<LiveStackTab>().Select(x => x.StackCount), Is.All.EqualTo(4));
                } catch (Exception ex) { failure = ex; } finally { loop.Continue = false; }
            }
            dispatcher.BeginInvoke(Run);
            Dispatcher.PushFrame(loop);
            Assert.That(failure, Is.Null, failure?.ToString());
        }
    }
}
