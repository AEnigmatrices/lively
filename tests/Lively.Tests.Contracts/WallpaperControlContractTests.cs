using Lively.Common.Helpers;
using Lively.Common.JsonConverters;
using Lively.Models.LivelyControls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class WallpaperControlContractTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [TestMethod]
    [DataRow("slider", typeof(SliderModel), "slider")]
    [DataRow("textbox", typeof(TextboxModel), "textbox")]
    [DataRow("dropdown", typeof(DropdownModel), "dropdown")]
    [DataRow("folder", typeof(FolderDropdownModel), "folderDropdown")]
    [DataRow("scaler", typeof(ScalerDropdownModel), "scalerDropdown")]
    [DataRow("button", typeof(ButtonModel), "button")]
    [DataRow("color", typeof(ColorPickerModel), "color")]
    [DataRow("checkbox", typeof(CheckboxModel), "checkbox")]
    [DataRow("label", typeof(LabelModel), "label")]
    public void ExistingControlTypeAndDictionaryNameArePreserved(string key, Type expected, string tag)
    {
        var control = LivelyPropertyUtil.GetControls(Fixture("all-controls.json"))[key];
        Assert.AreEqual(expected, control.GetType());
        Assert.AreEqual(tag, control.Type);
        Assert.AreEqual(key, control.Name);
    }

    [TestMethod]
    public void BundledMpvPropertiesRemainReadable()
    {
        var controls = LivelyPropertyUtil.GetControls(Fixture("mpv-properties.json"));
        Assert.AreEqual(8, controls.Count);
        foreach (var key in new[] { "saturation", "hue", "brightness", "contrast", "gamma" })
        {
            var slider = (SliderModel)controls[key];
            Assert.AreEqual(key, slider.Name);
            Assert.AreEqual(1d, slider.Step);
            Assert.AreEqual(0d, slider.Value);
        }
        Assert.AreEqual(0.01d, ((SliderModel)controls["speed"]).Step);
        Assert.AreEqual(3, ((ScalerDropdownModel)controls["scaler"]).Value);
        Assert.IsFalse(((CheckboxModel)controls["mute"]).Value);
    }

    [TestMethod]
    public void LoadingValuesSkipsNonInteractiveLabelsAndButtons()
    {
        var names = new List<string>();
        LivelyPropertyUtil.LoadProperty(Fixture("all-controls.json"), control => names.Add(control.Name));
        CollectionAssert.AreEquivalent(new[] { "slider", "textbox", "dropdown", "folder", "scaler", "color", "checkbox" }, names.ToArray());
    }

    [TestMethod]
    public void UnknownControlTypeIsRejected()
    {
        Assert.ThrowsException<NotSupportedException>(() =>
            JsonConvert.DeserializeObject<ControlModel>("""{"type":"unsupported-contract-test"}""", new LivelyControlModelConverter()));
    }
}
