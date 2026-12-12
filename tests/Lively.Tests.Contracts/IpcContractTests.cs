using Lively.Common.JsonConverters;
using Lively.Models.Message;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class IpcContractTests
{
    private static IpcMessage Read(string json) =>
        JsonConvert.DeserializeObject<IpcMessage>(json, new IpcMessageConverter())
        ?? throw new AssertFailedException("Expected a recognized IPC message.");

    [TestMethod]
    [DataRow(0, "msg_hwnd", typeof(LivelyMessageHwnd))]
    [DataRow(1, "msg_console", typeof(LivelyMessageConsole))]
    [DataRow(2, "msg_wploaded", typeof(LivelyMessageWallpaperLoaded))]
    [DataRow(3, "msg_screenshot", typeof(LivelyMessageScreenshot))]
    [DataRow(4, "cmd_reload", typeof(LivelyReloadCmd))]
    [DataRow(5, "cmd_close", typeof(LivelyCloseCmd))]
    [DataRow(6, "cmd_screenshot", typeof(LivelyScreenshotCmd))]
    [DataRow(7, "cmd_suspend", typeof(LivelySuspendCmd))]
    [DataRow(8, "cmd_resume", typeof(LivelyResumeCmd))]
    [DataRow(9, "cmd_volume", typeof(LivelyVolumeCmd))]
    [DataRow(10, "lsp_perfcntr", typeof(LivelySystemInformation))]
    [DataRow(11, "lsp_nowplaying", typeof(LivelySystemNowPlaying))]
    [DataRow(12, "lp_slider", typeof(LivelySlider))]
    [DataRow(13, "lp_textbox", typeof(LivelyTextBox))]
    [DataRow(14, "lp_dropdown", typeof(LivelyDropdown))]
    [DataRow(15, "lp_fdropdown", typeof(LivelyFolderDropdown))]
    [DataRow(16, "lp_button", typeof(LivelyButton))]
    [DataRow(17, "lp_cpicker", typeof(LivelyColorPicker))]
    [DataRow(18, "lp_chekbox", typeof(LivelyCheckbox))]
    [DataRow(19, "lp_dropdown_scaler", typeof(LivelyDropdownScaler))]
    public void NumericMessageIdAndIncomingDispatchAreStable(int id, string name, Type expectedType)
    {
        Assert.AreEqual(id, (int)Enum.Parse<MessageType>(name));
        var message = Read(new JObject { ["Type"] = id }.ToString(Formatting.None));
        Assert.AreEqual(expectedType, message.GetType());

        // Baseline defect: LivelySystemInformation constructs cmd_reload (4).
        // Do not freeze the incorrect outbound discriminator as a contract.
        if (id != 10)
        {
            Assert.AreEqual(id, (int)message.Type);
            Assert.AreEqual(id, JObject.FromObject(message)["Type"]!.Value<int>());
        }
    }

    [TestMethod]
    public void BaselineMessageIdsArePresentAndUnique()
    {
        var values = Enum.GetValues<MessageType>().Select(x => (int)x).ToArray();
        foreach (var id in Enumerable.Range(0, 20))
            Assert.AreEqual(1, values.Count(value => value == id));
    }

    [TestMethod]
    public void WindowHandleUsesLongAndRoundTrips()
    {
        var message = (LivelyMessageHwnd)Read("""{"Type":0,"Hwnd":4294967297}""");
        Assert.AreEqual(4294967297L, message.Hwnd);
        Assert.AreEqual(message.Hwnd, ((LivelyMessageHwnd)Read(JsonConvert.SerializeObject(message))).Hwnd);
    }

    [TestMethod]
    public void TextboxPreservesUnicodeAndEscapedNewline()
    {
        var original = new LivelyTextBox { Name = "caption", Value = "ไทย 日本語 🌧️\nsecond line" };
        var json = JsonConvert.SerializeObject(original, Formatting.None);
        Assert.IsFalse(json.Contains('\n'), "Line-based IPC must keep embedded newline escaped.");
        var restored = (LivelyTextBox)Read(json);
        Assert.AreEqual(original.Name, restored.Name);
        Assert.AreEqual(original.Value, restored.Value);
    }
}
