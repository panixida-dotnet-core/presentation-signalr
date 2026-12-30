using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation.Schemas;

public sealed class HubPayloadSchemaEmitterTests
{
    [Fact(DisplayName = "The generator emits schemas for ordinary DTOs and their serialized members")]
    public void EmitsSchemasForOrdinaryPayloads()
    {
        const string declarations = """
            using System;
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;
            using System.Text.Json.Serialization;

            public sealed record Payload(Guid? Id, DateTimeOffset Date, bool Enabled, byte[] Data, string[] Tags,
                IReadOnlyList<int?> Values, Dictionary<string, Member> Members, PayloadKind Kind, Member Field,
                MemberWithConstructors Other, NamedMember? Named, Box<Box<Initialized>> Nested);

            public sealed record Box<T>(T Value);

            public sealed class Initialized
            {
                [SetsRequiredMembers]
                public Initialized(int count, string? note, int readOnly, [AllowNull] string hint, [DisallowNull] string? key)
                {
                    Count = count;
                    Note = note;
                    ReadOnly = readOnly;
                    Hint = hint ?? "default";
                    Key = key;
                    Name = "default";
                }

                [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
                public int Count { get; }

                [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
                public string? Note { get; }

                public string Hint { get; }

                public string? Key { get; }

                [JsonIgnore(Condition = JsonIgnoreCondition.WhenReading)]
                public int ReadOnly { get; }

                [JsonIgnore(Condition = JsonIgnoreCondition.WhenReading)]
                public string? Presentation { get; init; }

                [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
                public string? WriteOnly { get; init; }

                public required string Name { get; init; }
            }

            public enum PayloadKind { A, B }

            public struct Member
            {
                public double Count { get; set; }
            }

            public class MemberWithConstructors
            {
                public MemberWithConstructors() { }
                public MemberWithConstructors(string? value) { Value = value; }
                public string? Value { get; }
            }

            public class BaseMember
            {
                public virtual string Visible => "";
                public virtual string Hidden => "";
            }

            public sealed class NamedMember : BaseMember
            {
                [JsonConstructor]
                public NamedMember(int count, string? note = null) { Count = count; Note = note; }

                public static string Static => "";
                public string this[int index] => "";
                private string Private => "";
                public string SetOnly { set { } }

                public required string Name { get; init; }
                [JsonRequired]
                public bool Selected { get; init; }
                [JsonPropertyName("member_count")]
                public int Count { get; }
                public string? Note { get; }

                [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
                public override string Visible => "";
                [JsonIgnore]
                public override string Hidden => "";
            }
            """;
        var (result, _) = Compile(declarations + DocumentedSource("public Payload Echo(Payload input) => input;"));

        var source = result.GeneratedTrees.Single().GetText(TestContext.Current.CancellationToken).ToString();
        source.ShouldContain("ResultSchema = new");
        source.ShouldContain("Schema = new");
        source.ShouldContain("\"member_count\"");
        source.ShouldContain("\"additionalProperties\"");
        source.ShouldContain("\"uuid\"");
        source.ShouldNotContain("\"Hidden\"");
    }

    [Fact(DisplayName = "The generator supports typed and untyped string enum converters in both directions")]
    public void EmitsSchemasForStringEnums()
    {
        const string declarations = """
            using System.Text.Json.Serialization;

            [JsonConverter(typeof(JsonStringEnumConverter))]
            public enum Mode { Duel }

            [JsonConverter(typeof(JsonStringEnumConverter<State>))]
            public enum State { Ready }

            [JsonConverter(typeof(StrictConverter<Kind>))]
            public enum Kind { Match }

            public sealed class StrictConverter<T>() : JsonStringEnumConverter<T>(allowIntegerValues: false)
                where T : struct, System.Enum;
            """;

        var (result, _) = Compile(declarations + DocumentedSource("public Kind Read(Mode mode, State? state) => Kind.Match;"));

        var source = result.GeneratedTrees.Single().GetText(TestContext.Current.CancellationToken).ToString();
        source.ShouldContain("JsonStringEnumConverter<global::Mode>()");
        source.ShouldContain("JsonStringEnumConverter<global::State>()");
        source.ShouldContain("StrictConverter<global::Kind>()");
    }

    [Fact(DisplayName = "String enum converters that cannot be constructed by the generator require explicit metadata")]
    public void OmitsSchemasForUnsupportedEnumConverters()
    {
        const string declarations = """
            using System.Text.Json.Serialization;

            [JsonConverter(typeof(InternalConverter))]
            public enum Internal { A }
            internal sealed class InternalConverter : JsonStringEnumConverter<Internal>;

            [JsonConverter(typeof(Container.NestedConverter))]
            public enum Nested { A }
            public class Container
            {
                public sealed class NestedConverter : JsonStringEnumConverter<Nested>;
            }

            [JsonConverter(typeof(AbstractConverter))]
            public enum Abstract { A }
            public abstract class AbstractConverter : JsonStringEnumConverter<Abstract>;

            [JsonConverter(typeof(CustomConverter))]
            public enum Custom { A }
            public sealed class CustomConverter : JsonStringEnumConverter<Custom>
            {
                private CustomConverter() { }
                public CustomConverter(int value) { }
            }

            [JsonConverter(typeof(RequiredConverter))]
            public enum Required { A }
            public sealed class RequiredConverter : JsonStringEnumConverter<Required>
            {
                public required int Value { get; init; }
            }

            [JsonConverter(typeof(FieldConverter))]
            public enum Field { A }
            public sealed class FieldConverter : JsonStringEnumConverter<Field>
            {
                public required int Value;
            }

            [JsonConverter(typeof(JsonStringEnumConverter<Custom>))]
            public enum Mismatched { A }
            """;

        var (result, _) = Compile(declarations + DocumentedSource("""
            public Internal First() => default;
            public Nested Second() => default;
            public Abstract Third() => default;
            public Custom Fourth() => default;
            public Required Fifth() => default;
            public Field Sixth() => default;
            public Mismatched Seventh() => default;
            """));

        result.GeneratedTrees.Single().GetText(TestContext.Current.CancellationToken).ToString().ShouldNotContain("ResultSchema =");
    }

    [Fact(DisplayName = "The generator defers custom and unsupported JSON contracts to explicit contexts")]
    public void OmitsSchemasForContractsThatNeedExplicitMetadata()
    {
        const string declarations = """
            using System;
            using System.Collections;
            using System.Collections.Generic;
            using System.Text.Json;
            using System.Text.Json.Serialization;

            [JsonConverter(typeof(JsonNumberEnumConverter<CustomKind>))]
            public enum CustomKind { A }

            public sealed record ExpandingPayload<T>(ExpandingPayload<List<T>>? Next);

            public interface InterfacePayload { string Value { get; } }
            public abstract class AbstractPayload;
            public sealed class RecursivePayload { public RecursivePayload? Next { get; init; } }
            public sealed class Sequence : IEnumerable<string>
            {
                public IEnumerator<string> GetEnumerator() => throw new NotImplementedException();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
            public sealed class IncludedField { [JsonInclude] public int Value; }
            public sealed class IncludedProperty { [JsonInclude] private int Value { get; set; } }
            public sealed class ExtensionPayload { [JsonExtensionData] public Dictionary<string, JsonElement>? Values { get; init; } }
            public sealed class UntypedMember { public object? Value { get; init; } }
            public class BasePayload { public string? Value { get; init; } }
            public sealed class ShadowedProperty : BasePayload
            {
                [JsonPropertyName("other")]
                public new string? Value { get; init; }
            }
            [JsonPolymorphic]
            public class PolymorphicBase;
            public sealed class PolymorphicChild : PolymorphicBase;
            """;
        var source = declarations + DocumentedSource("""
            public CustomKind? Custom() => null;
            public InterfacePayload Interface() => null!;
            public AbstractPayload Abstract() => null!;
            public RecursivePayload Recursive() => null!;
            public ExpandingPayload<int> Expanding() => null!;
            public Sequence Enumerable() => null!;
            public object Untyped() => null!;
            public System.Threading.CancellationToken Framework() => default;
            public int[,] Matrix() => null!;
            public object[] UntypedItems() => [];
            public Dictionary<int, string> NonStringKeys() => [];
            public Dictionary<string, object> UntypedValues() => [];
            public IncludedField Field() => new();
            public IncludedProperty Property() => new();
            public ExtensionPayload Extension() => new();
            public UntypedMember Unknown() => new();
            public ShadowedProperty Shadowed() => new();
            public PolymorphicChild Polymorphic() => new();
            """);

        var (result, _) = Compile(source);

        result.GeneratedTrees.Single().GetText(TestContext.Current.CancellationToken).ToString().ShouldNotContain("ResultSchema =");
    }
}
