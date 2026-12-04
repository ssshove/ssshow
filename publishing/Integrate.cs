using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Integrate the UI and the resumable upload path in the published 1.0.1 base.
class Integrate
{
    static FieldDefinition Field(TypeDefinition type, string name) { return type.Fields.Single(f => f.Name == name); }
    static MethodDefinition Method(TypeDefinition type, string name) { return type.Methods.Single(f => f.Name == name); }
    static Instruction FieldOp(MethodDefinition method, OpCode opcode, string name)
    {
        return method.Body.Instructions.Single(i => i.OpCode == opcode && ((FieldReference)i.Operand).Name == name);
    }
    static void Add(MethodDefinition method, Instruction target, params Instruction[] items)
    {
        foreach (var item in items) method.Body.GetILProcessor().InsertBefore(target, item);
    }
    static void RemoveRange(Instruction start, Instruction end)
    {
        for (var i = start; i != end; i = i.Next) { i.OpCode = OpCodes.Nop; i.Operand = null; }
    }
    static void Widen(MethodDefinition method)
    {
        var codes = typeof(OpCodes).GetFields().ToDictionary(f => f.Name, f => (OpCode)f.GetValue(null));
        foreach (var i in method.Body.Instructions.Where(i => i.OpCode.OperandType == OperandType.ShortInlineBrTarget))
        {
            string name = i.OpCode.Code.ToString();
            i.OpCode = codes[name.Substring(0, name.Length - 2)];
        }
    }
    static void ModifyGui(ModuleDefinition m, string folder)
    {
        var resource = (EmbeddedResource)m.Resources.Single(r => r.Name == "Studio.xaml");
        string xml = Encoding.UTF8.GetString(resource.GetResourceData());
        int privacy = xml.IndexOf("<ComboBox Name=\"Privacy\"", StringComparison.Ordinal);
        int close = xml.IndexOf("</ComboBox>", privacy, StringComparison.Ordinal);
        xml = xml.Insert(close + "</ComboBox>".Length, File.ReadAllText(Path.Combine(folder, "schedule.xaml")));
        xml = xml.Insert(close, "<ComboBoxItem Content=\"По расписанию\"/>");
        int title = xml.LastIndexOf("<TextBlock", xml.IndexOf("Text=\"Название ролика\"", StringComparison.Ordinal), StringComparison.Ordinal);
        xml = xml.Insert(title, "<TextBlock Name=\"DraftNotice\" Visibility=\"Collapsed\" TextWrapping=\"Wrap\" Style=\"{StaticResource body}\" Margin=\"0,0,0,8\"/>");
        int history = xml.IndexOf("<Button Name=\"UploadHistoryButton\"", StringComparison.Ordinal);
        int end = xml.IndexOf("</Expander>", history, StringComparison.Ordinal) + "</Expander>".Length;
        xml = xml.Insert(end, File.ReadAllText(Path.Combine(folder, "result.xaml")));
        m.Resources[m.Resources.IndexOf(resource)] = new EmbeddedResource(resource.Name, resource.Attributes, Encoding.UTF8.GetBytes(xml));
    }
    static void Main(string[] args)
    {
        var m = ModuleDefinition.ReadModule(args[0]);
        var old = ModuleDefinition.ReadModule(args[1]);
        var plan = m.GetType("Publication");
        var studio = m.GetType("Studio");
        var youtube = m.GetType("YouTube");
        var closure = studio.NestedTypes.Single(t => t.Fields.Any(f => f.Name=="uploadPath") && t.Fields.Any(f => f.Name=="link"));
        var start = Method(studio.NestedTypes.Single(t => t.Name.StartsWith("<StartUpload>")), "MoveNext");
        var publisher = youtube.NestedTypes.Single(t => t.Name.StartsWith("<Publish>"));
        var uploader = youtube.NestedTypes.Single(t => t.Name.StartsWith("<Upload>"));
        var upload = Method(uploader, "MoveNext");
        var captured = Field(closure, "privacy");
        var locals = start.DeclaringType.Fields.Single(f => f.FieldType.FullName == closure.FullName);
        var owner = Field(start.DeclaringType, "<>4__this");
        var win = Field(studio, "Window");
        ModifyGui(m, args[2]);
        var ctor = Method(studio, ".ctor");
        Add(ctor, ctor.Body.Instructions.Last(), Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, win),
            Instruction.Create(OpCodes.Call, Method(plan, "Attach")));

        var drafts = m.GetType("UploadDraft");
        var selectedFile = Field(studio, "upload");
        Add(ctor, ctor.Body.Instructions.Last(), Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Ldfld, win), Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, selectedFile),
            Instruction.Create(OpCodes.Call, Method(drafts, "Attach")), Instruction.Create(OpCodes.Stfld, selectedFile),
            Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, win), Instruction.Create(OpCodes.Call, Method(drafts, "Resume")));

        foreach (var picker in studio.Methods.Where(x => x.HasBody && x.Name != ".ctor" &&
            x.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && i.Operand == selectedFile)))
        {
            foreach (var name in picker.Body.Instructions.Where(i => i.OpCode == OpCodes.Call && ((MethodReference)i.Operand).Name == "GetFileNameWithoutExtension" &&
                i.Previous.OpCode == OpCodes.Ldfld && i.Previous.Operand == selectedFile).ToList())
                Add(picker, name.Next, Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, win),
                    Instruction.Create(OpCodes.Call, Method(drafts, "TitleForFile")));
        }

        // Replace the three-option UI lookup with one immutable per-upload plan.
        Widen(start);
        var store = FieldOp(start, OpCodes.Stfld, "privacy");
        var mode = start.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand=="private");
        var array = mode;
        while (array.OpCode != OpCodes.Newarr) array = array.Previous;
        RemoveRange(array.Previous, store);
        Add(start, store, Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, owner),
            Instruction.Create(OpCodes.Ldfld, win), Instruction.Create(OpCodes.Call, Method(plan, "Read")));
        foreach (var t in new[]{closure, publisher, uploader}) Field(t, "privacy").FieldType = plan;
        foreach (var name in new[]{"Publish","Upload"}) Method(youtube, name).Parameters.Single(p=>p.Name=="privacy").ParameterType = plan;

        // Preserve the snippet and build the YouTube status once per upload.
        Widen(upload);
        var loadPlan = FieldOp(upload, OpCodes.Ldfld, "privacy");
        var oldStatus = loadPlan.Next;
        var oldMetadata = oldStatus.Next;
        if (oldStatus.OpCode!=OpCodes.Newobj || oldMetadata.OpCode!=OpCodes.Newobj || oldMetadata.Next.OpCode!=OpCodes.Stfld) throw new Exception("Unknown metadata builder");
        ((FieldReference)oldMetadata.Next.Operand).Resolve().FieldType = m.TypeSystem.Object;
        oldStatus.OpCode = OpCodes.Nop; oldStatus.Operand = null;
        oldMetadata.OpCode = OpCodes.Call; oldMetadata.Operand = Method(plan,"Metadata");
        var response = uploader.Fields.Single(f => f.Name.StartsWith("<result>"));
        var afterResponse = FieldOp(upload, OpCodes.Stfld, response.Name).Next;
        Add(upload, afterResponse, Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, Field(uploader, "privacy")),
            Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, response), Instruction.Create(OpCodes.Callvirt, Method(plan, "CheckResponse")));

        var prompt = start.Body.Instructions.Single(i => i.OpCode==OpCodes.Ldstr && (string)i.Operand=="Видео загружено. Открыть его на YouTube?");
        var exit = prompt;
        while(exit.OpCode != OpCodes.Leave) exit = exit.Next;
        // Incoming branches skip the result if there is no link or the window is closing.
        Add(start, prompt, Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, locals), Instruction.Create(OpCodes.Ldfld,Field(closure,"link")),
            Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, locals), Instruction.Create(OpCodes.Ldfld, Field(closure,"title")),
            Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldfld, locals), Instruction.Create(OpCodes.Ldfld, captured),
            Instruction.Create(OpCodes.Call, Method(plan, "ShowResult")));
        RemoveRange(prompt, exit);
        m.Name = old.Name;
        m.Assembly.Name.Name = old.Assembly.Name.Name;
        m.Assembly.Name.Version = new Version(1,0,3,0);
        foreach (var r in old.Resources.Cast<EmbeddedResource>().Where(r=>r.Name!="Studio.xaml"))
            if (!((EmbeddedResource)m.Resources.Single(x=>x.Name==r.Name)).GetResourceData().SequenceEqual(r.GetResourceData()))
                throw new Exception("Changed base resource: "+r.Name);
        m.Write(args[3]);
    }
}
