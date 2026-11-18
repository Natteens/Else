using System.Reflection;
using System.Reflection.Emit;
using System.Numerics;
using System.Text.Json.Nodes;
using Else.Editor;
using Xunit;

namespace Else.Tests;

public sealed class EditorPrototypeTests
{
    [Fact]
    public void OpensRealProjectAndProjectsTheAuthoredSprite()
    {
        var sandbox = FindSandbox();
        using var project = EditorProject.Open(Path.Combine(sandbox, "Else.Sandbox.elseproject"), typeof(Sandbox.RectanglePlayerController).Assembly.Location);
        Assert.Equal("Else Sandbox", project.Settings.Name);
        var player = Assert.Single(project.Hierarchy, row => row.Object.Name == "Player");
        Assert.Equal(Guid.Parse("d62d2522-7505-452d-92ba-ab8678c884d4"), player.Object.Id);
        Assert.Contains(project.Assets, entry => entry.Path == "Art/Player.png");
        Assert.DoesNotContain(project.Assets, entry => entry.Path.EndsWith(".meta"));
        Assert.NotNull(project.Metadata(player.Object.Components[0]));
        var sprite = Assert.Single(project.Sprites);
        var projected = sprite.Project(new View2D(Vector2.Zero, new(1280, 720), 72));
        Assert.Equal(new Vector2(442, 234), projected.A.Position);
        Assert.Equal(new Vector2(550, 342), projected.C.Position);
        Assert.Single(project.Rasters);
    }

    [Fact]
    public void InspectionDoesNotConstructComponentsOrInvokeSetters()
    {
        var temp = Directory.CreateTempSubdirectory("else-editor-test-");
        try
        {
            var source = FindSandbox();
            var config = Path.Combine(temp.FullName, "Test.elseproject");
            File.Copy(Path.Combine(source, "Else.Sandbox.elseproject"), config);
            foreach (string file in Directory.EnumerateFiles(Path.Combine(source, "Assets"), "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(temp.FullName, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination);
            }
            string assembly = Path.Combine(temp.FullName, "Authoring.dll");
            WriteProbeAssembly(assembly);
            string scene = Path.Combine(temp.FullName, "Assets", "Scenes", "Main.scene");
            var doc = JsonNode.Parse(File.ReadAllText(scene))!;
            var objects = doc["objects"]!.AsArray();
            var player = objects[0]!;
            var reset = objects[1]!;
            reset["parent"] = player["id"]!.DeepClone();
            player["components"]!.AsArray().Add(new JsonObject
            {
                ["id"] = Guid.NewGuid().ToString(), ["type"] = "Authoring.Probe",
                ["enabled"] = true, ["values"] = new JsonObject { ["Danger"] = 4, ["Hidden"] = 6 }
            });
            File.WriteAllText(scene, doc.ToJsonString());
            using var project = EditorProject.Open(config, assembly);
            var authored = project.Hierarchy[0].Object.Components[^1];
            Assert.NotNull(project.Metadata(authored));
            Assert.Equal("Danger", Assert.Single(project.InspectorValues(authored)).Key);
            var member = Assert.Single(project.Metadata(authored)!.Members, item => item.Name == "Danger");
            project.Document.SetValue(project.Hierarchy[0].Object.Id, authored.Id, member,
                System.Text.Json.JsonSerializer.SerializeToElement(12));
            project.Document.Save();
            Assert.Equal(1, project.Hierarchy.Single(row => row.Object.Name == "Reset Point").Depth);
            Assert.Single(project.Sprites);
        }
        finally { temp.Delete(recursive: true); }
    }

    [Fact]
    public void MissingAndCanceledProjectsFailWithoutInvokingRuntime()
    {
        var sandbox = FindSandbox();
        Assert.Throws<FileNotFoundException>(() => EditorProject.Open(Path.Combine(sandbox, "Absent.elseproject")));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => EditorProject.Open(Path.Combine(sandbox, "Else.Sandbox.elseproject"),
            cancellationToken: cancel.Token));
    }

    [Fact]
    public void CameraZoomRetainsPointUnderCursorAndPanIsIndependent()
    {
        var camera = new EditorCamera();
        var bounds = new Vector2(1280, 720);
        var point = new Vector2(3, -2);
        var cursor = camera.View(bounds).Project(point);
        camera.ZoomAt(2, cursor, bounds);
        Assert.True(Vector2.Distance(cursor, camera.View(bounds).Project(point)) < 0.001f);
        camera.Pan(new(24, -12), bounds);
        Assert.True(Vector2.Distance(cursor + new Vector2(24, -12), camera.View(bounds).Project(point)) < 0.001f);
        Assert.True(float.IsFinite(camera.View(Vector2.Zero).PixelsPerUnit));
        camera.Reset();
        Assert.Equal(Vector2.Zero, camera.Center);
    }

    [Fact]
    public void GraphMaintainsTypedEndpointsAndRemovesIncidentEdges()
    {
        var graph = new DialogueGraph();
        var line = graph.Add(DialogueKind.Line, "Hello");
        var choice = graph.Add(DialogueKind.Choice);
        var end = graph.Add(DialogueKind.End);
        var flow = new Endpoint(line.Id, "next");
        var text = new Endpoint(line.Id, "text");
        var input = new Endpoint(choice.Id, "in");
        var label = new Endpoint(choice.Id, "label");
        Assert.NotEqual(line.Id, choice.Id);
        Assert.Null(graph.Connect(flow, input));
        Assert.Null(graph.Connect(text, label));
        Assert.NotNull(graph.Connect(flow, input));
        Assert.NotNull(graph.Connect(text, new(end.Id, "in")));
        Assert.NotNull(graph.Connect(new(line.Id, "absent"), input));
        Assert.NotNull(new DialogueGraph().Connect(flow, input));
        graph.Disconnect(new(flow, input));
        graph.Remove(line.Id);
        Assert.Empty(graph.Connections);
        Assert.False(graph.TryPort(text, out _));
    }

    [Fact]
    public void RuntimeAndSandboxHaveNoEditorAssemblyReferences()
    {
        foreach (var assembly in new[] { typeof(Component).Assembly, typeof(Sandbox.RectanglePlayerController).Assembly })
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), name =>
                name.Name!.StartsWith("Avalonia", StringComparison.Ordinal) ||
                name.Name.StartsWith("Dock.", StringComparison.Ordinal) || name.Name == "Else.Editor");
    }

    internal static string FindSandbox()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var sample = Path.Combine(directory.FullName, "samples", "Else.Sandbox");
            if (File.Exists(Path.Combine(sample, "Else.Sandbox.elseproject"))) return sample;
        }
        throw new DirectoryNotFoundException("Sandbox project checkout not found.");
    }

    private static void WriteProbeAssembly(string path)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("Authoring"), typeof(object).Assembly);
        var type = assembly.DefineDynamicModule("Authoring").DefineType("Authoring.Probe", TypeAttributes.Public, typeof(Component));
        var constructor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
        var init = constructor.GetILGenerator();
        init.Emit(OpCodes.Ldarg_0);
        init.Emit(OpCodes.Call, typeof(Component).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, Type.EmptyTypes, null)!);
        Throw(init);
        var property = type.DefineProperty("Danger", PropertyAttributes.None, typeof(int), null);
        var attributes = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;
        var get = type.DefineMethod("get_Danger", attributes, typeof(int), Type.EmptyTypes);
        var set = type.DefineMethod("set_Danger", attributes, typeof(void), [typeof(int)]);
        Throw(get.GetILGenerator());
        Throw(set.GetILGenerator());
        property.SetGetMethod(get);
        property.SetSetMethod(set);
        property.SetCustomAttribute(new CustomAttributeBuilder(typeof(SerializeAttribute).GetConstructor(Type.EmptyTypes)!, []));
        type.DefineField("Hidden", typeof(int), FieldAttributes.Public)
            .SetCustomAttribute(new CustomAttributeBuilder(typeof(HideInInspectorAttribute).GetConstructor(Type.EmptyTypes)!, []));
        Throw(type.DefineMethod("Awake", MethodAttributes.Private, typeof(void), Type.EmptyTypes).GetILGenerator());
        type.CreateType();
        assembly.Save(path);

        static void Throw(ILGenerator method)
        {
            method.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor(Type.EmptyTypes)!);
            method.Emit(OpCodes.Throw);
        }
    }
}
