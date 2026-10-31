using System.Runtime.InteropServices;
using System.Reflection;
NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(),(name,asm,path)=>name=="TestMonoRuntime"?NativeLibrary.Load(args[0]):IntPtr.Zero);
Environment.SetEnvironmentVariable("SIA_MONO_GAME_MANAGED",args[1]);Environment.SetEnvironmentVariable("SIA_MONO_PACKAGE",args[2]);
Environment.SetEnvironmentVariable("MONO_PATH",args[1]+";"+args[2]);
Environment.SetEnvironmentVariable("SIA_MONO_TEST_INPUTS",args[4]);Environment.SetEnvironmentVariable("SIA_MONO_TEST_OUTPUT",args[5]);
Mono.mono_set_assemblies_path(args[1]+";"+args[2]);
Mono.mono_set_dirs(args[1],Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(args[0]))!,"etc"));
var domain=Mono.mono_jit_init_version("SmartArrangeOfflineMono","v4.0.30319");if(domain==IntPtr.Zero)throw new Exception("Mono init failed");
var assembly=Mono.mono_domain_assembly_open(domain,args[3]);if(assembly==IntPtr.Zero)throw new Exception("Mono assembly open failed");
var image=Mono.mono_assembly_get_image(assembly);var cls=Mono.mono_class_from_name(image,"",args.Length>6?args[6]:"MonoRuntimeTests");var method=Mono.mono_class_get_method_from_name(cls,"Run",0);
var result=Mono.mono_runtime_invoke(method,IntPtr.Zero,IntPtr.Zero,out var ex);
int code=1;
if(ex!=IntPtr.Zero){var text=Mono.mono_object_to_string(ex,out var nested);if(nested==IntPtr.Zero){var utf=Mono.mono_string_to_utf8(text);Console.WriteLine(Marshal.PtrToStringUTF8(utf));Mono.mono_free(utf);}else Console.WriteLine("Mono exception formatting failed");}
else code=Marshal.ReadInt32(Mono.mono_object_unbox(result));
Console.WriteLine("EMBEDDED_MONO exit="+code+" UnityGameLaunched=False installed=False");Environment.ExitCode=code;
// Process exit releases this isolated test VM. No game process/domain is touched.
internal static class Mono
{
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern void mono_set_assemblies_path(string path);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern void mono_set_dirs(string path,string config);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_jit_init_version(string name,string version);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_domain_assembly_open(IntPtr domain,string path);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_assembly_get_image(IntPtr assembly);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_class_from_name(IntPtr image,string ns,string name);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_class_get_method_from_name(IntPtr cls,string name,int parameters);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_runtime_invoke(IntPtr method,IntPtr obj,IntPtr args,out IntPtr exception);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_object_to_string(IntPtr obj,out IntPtr exception);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_string_to_utf8(IntPtr text);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern void mono_free(IntPtr memory);
 [DllImport("TestMonoRuntime",CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr mono_object_unbox(IntPtr obj);
}
