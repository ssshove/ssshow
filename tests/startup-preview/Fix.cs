using System;
using System.IO;
using System.Linq;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

class Fix
{
    // At cold start the WPF window exists before Application.Run installs the
    // dispatcher context. Give the preview await its owning dispatcher even then.
    // The try/finally scopes the context to the synchronous kickoff only.
    static void BindPreviewToWindow(MethodDefinition method, FieldDefinition window,
        MethodReference current, MethodReference set, MethodReference dispatcher, MethodReference contextCtor)
    {
        var body = method.Body;
        var il = body.GetILProcessor();
        var original = body.Instructions.First();
        var ret = body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
        if (body.ExceptionHandlers.Count != 0 || !body.Instructions.Any(i => i.Operand is MethodReference &&
            ((MethodReference)i.Operand).DeclaringType.Name == "AsyncVoidMethodBuilder" &&
            ((MethodReference)i.Operand).Name == "Start")) throw new InvalidDataException(method.Name);
        var previous = new VariableDefinition(current.ReturnType);
        body.Variables.Add(previous);
        body.InitLocals = true;
        il.InsertBefore(original, il.Create(OpCodes.Call, current));
        il.InsertBefore(original, il.Create(OpCodes.Stloc, previous));
        il.InsertBefore(original, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(original, il.Create(OpCodes.Ldfld, window));
        il.InsertBefore(original, il.Create(OpCodes.Callvirt, dispatcher));
        il.InsertBefore(original, il.Create(OpCodes.Newobj, contextCtor));
        il.InsertBefore(original, il.Create(OpCodes.Call, set));
        var restore = il.Create(OpCodes.Ldloc, previous);
        il.InsertBefore(ret, il.Create(OpCodes.Leave, ret));
        il.InsertBefore(ret, restore);
        il.InsertBefore(ret, il.Create(OpCodes.Call, set));
        il.InsertBefore(ret, il.Create(OpCodes.Endfinally));
        body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Finally) {
            TryStart=original, TryEnd=restore, HandlerStart=restore, HandlerEnd=ret
        });
    }

    static void Main(string[] a)
    {
        using (var app=ModuleDefinition.ReadModule(a[0]))
        using (var core=ModuleDefinition.ReadModule(Path.Combine(a[2],"mscorlib.dll")))
        using (var wpf=ModuleDefinition.ReadModule(Path.Combine(a[2],"WindowsBase.dll")))
        {
            if (app.Assembly.Name.Version!=new Version(1,0,5,0)) throw new InvalidDataException("Expected 1.0.5");
            var sync=core.GetType("System.Threading.SynchronizationContext");
            var current=app.ImportReference(sync.Methods.Single(m=>m.Name=="get_Current"));
            var set=app.ImportReference(sync.Methods.Single(m=>m.Name=="SetSynchronizationContext"));
            var dispatcher=app.ImportReference(wpf.GetType("System.Windows.Threading.DispatcherObject").Methods.Single(m=>m.Name=="get_Dispatcher"));
            var contextCtor=app.ImportReference(wpf.GetType("System.Windows.Threading.DispatcherSynchronizationContext").Methods.Single(m=>
                m.IsConstructor && m.Parameters.Count==1 && m.Parameters[0].ParameterType.Name=="Dispatcher"));
            var design=app.GetType("StudioDesign");
            foreach (var name in new[]{"RenderOne","RenderMaterials"})
                BindPreviewToWindow(design.Methods.Single(m=>m.Name==name),design.Fields.Single(f=>f.Name=="window"),
                    current,set,dispatcher,contextCtor);
            foreach (var name in new[]{"Studio.xaml","Legacy.xaml"}) {
                var old=app.Resources.OfType<EmbeddedResource>().Single(r=>r.Name==name);
                var x=Encoding.UTF8.GetString(old.GetResourceData());
                var label="Title=\"ssshow 1.0.5 · ";
                if (!x.Contains(label)) throw new InvalidDataException(name);
                x=x.Replace(label,"Title=\"ssshow 1.0.5.1 · Тест запуска · ");
                app.Resources[app.Resources.IndexOf(old)]=new EmbeddedResource(name,old.Attributes,Encoding.UTF8.GetBytes(x));
            }
            app.Assembly.Name.Version=new Version(1,0,5,1);
            // Stable 1.0.5 is older than this candidate. A later official update can replace it.
            app.Name="ssshow.exe";
            app.Write(a[1]);
        }
    }
}
