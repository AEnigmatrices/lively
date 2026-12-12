using Google.Protobuf.Reflection;
using Lively.Grpc.Common.Proto.Commands;
using Lively.Grpc.Common.Proto.Desktop;
using Lively.Grpc.Common.Proto.Display;
using Lively.Grpc.Common.Proto.Settings;
using Lively.Grpc.Common.Proto.Update;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Lively.Tests.Contracts;

[TestClass]
public sealed class ProtobufContractTests
{
    private static FileDescriptor GetDescriptor(string schema) => schema switch
    {
        "commands" => CommandsReflection.Descriptor,
        "display" => DisplayReflection.Descriptor,
        "settings" => SettingsReflection.Descriptor,
        "update" => UpdateReflection.Descriptor,
        "wallpaper" => WallpaperReflection.Descriptor,
        _ => throw new ArgumentOutOfRangeException(nameof(schema))
    };

    private static string Flag(bool value) => value ? "1" : "0";

    [TestMethod]
    [DataRow("commands")]
    [DataRow("display")]
    [DataRow("settings")]
    [DataRow("update")]
    [DataRow("wallpaper")]
    public void GeneratedDescriptorMatchesBaseline(string schema)
    {
        // Descriptors originate in the compiled production Grpc.Common assembly,
        // not from compiling a second copy of the historical .proto files.
        var proto = GetDescriptor(schema).ToProto();
        var records = new List<string> { $"syntax|{proto.Syntax}", $"package|{proto.Package}" };
        records.AddRange(proto.Dependency.Select(x => $"import|{x}"));

        foreach (var service in proto.Service)
        {
            var full = $"{proto.Package}.{service.Name}";
            records.Add($"service|{full}");
            foreach (var method in service.Method)
                records.Add($"rpc|{full}.{method.Name}|{method.InputType.TrimStart('.')}|{method.OutputType.TrimStart('.')}|{Flag(method.ClientStreaming)}|{Flag(method.ServerStreaming)}|{Flag(method.Options?.Deprecated ?? false)}");
        }

        foreach (var message in proto.MessageType)
        {
            var full = $"{proto.Package}.{message.Name}";
            records.Add($"message|{full}");

            // These constructs are absent at baseline. If introduced, review
            // compatibility and extend this normalization explicitly.
            Assert.AreEqual(0, message.NestedType.Count, full);
            Assert.AreEqual(0, message.EnumType.Count, full);
            Assert.AreEqual(0, message.OneofDecl.Count, full);
            Assert.AreEqual(0, message.Extension.Count, full);
            Assert.AreEqual(0, message.ExtensionRange.Count, full);
            Assert.AreEqual(0, message.ReservedRange.Count, full);
            Assert.AreEqual(0, message.ReservedName.Count, full);

            foreach (var field in message.Field)
            {
                var type = field.Type switch
                {
                    FieldDescriptorProto.Types.Type.Message or FieldDescriptorProto.Types.Type.Enum
                        => field.TypeName.TrimStart('.'),
                    _ => field.Type.ToString().ToLowerInvariant()
                };
                records.Add($"field|{full}|{field.Number}|{field.Name}|{field.Label.ToString().ToLowerInvariant()}|{type}|{Flag(field.Options?.Deprecated ?? false)}|{Flag(field.Proto3Optional)}");
            }
        }

        foreach (var enumeration in proto.EnumType)
        {
            var full = $"{proto.Package}.{enumeration.Name}";
            records.Add($"enum|{full}");
            Assert.AreEqual(0, enumeration.ReservedRange.Count, full);
            Assert.AreEqual(0, enumeration.ReservedName.Count, full);
            foreach (var value in enumeration.Value)
                records.Add($"enum-value|{full}|{value.Number}|{value.Name}");
        }

        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Protobuf", schema + ".contract.txt");
        var expected = File.ReadAllLines(fixture).Where(line => line.Length > 0).OrderBy(line => line, StringComparer.Ordinal).ToArray();
        var actual = records.OrderBy(line => line, StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(expected, actual, $"Protobuf contract drift in {schema}. Review compatibility before updating the fixture.");
    }

    [TestMethod]
    public void BaselineServiceAndSchemaInventoryIsPreserved()
    {
        var schemas = new[] { "commands", "display", "settings", "update", "wallpaper" }
            .Select(name => GetDescriptor(name).ToProto()).ToArray();
        var services = schemas.SelectMany(schema => schema.Service).ToArray();
        var methods = services.SelectMany(service => service.Method).ToArray();
        var messages = schemas.SelectMany(schema => schema.MessageType).ToArray();
        var fields = messages.SelectMany(message => message.Field).ToArray();
        var enums = schemas.SelectMany(schema => schema.EnumType).ToArray();

        Assert.AreEqual(5, services.Length);
        Assert.AreEqual(37, methods.Length);
        Assert.AreEqual(31, methods.Count(method => !method.ClientStreaming && !method.ServerStreaming));
        Assert.AreEqual(6, methods.Count(method => !method.ClientStreaming && method.ServerStreaming));
        Assert.AreEqual(0, methods.Count(method => method.ClientStreaming));
        Assert.AreEqual(1, methods.Count(method => method.Options?.Deprecated == true));
        Assert.AreEqual(33, messages.Length);
        Assert.AreEqual(175, fields.Length);
        Assert.AreEqual(5, fields.Count(field => field.Options?.Deprecated == true));
        Assert.AreEqual(26, enums.Length);
        Assert.AreEqual(122, enums.Sum(enumeration => enumeration.Value.Count));
        Assert.AreEqual(74, SettingsDataModel.Descriptor.Fields.InDeclarationOrder().Count);
    }
}
