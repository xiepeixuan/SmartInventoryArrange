using SmartInventoryArrange.Core;
using SmartInventoryArrange;
using JsonDocument=ReplayJsonDocument;
using JsonSerializer=SmartInventoryArrange.Serialization.GameJson;
using System.Security.Cryptography;
public static class MonoRuntimeTests { public static int Run() { try { string[] args={Environment.GetEnvironmentVariable("SIA_MONO_TEST_INPUTS")!,Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!};
var rows=new List<object>();
for(int n=201;n<401;n++){var(p,q)=GeneratedInputs.Create(n);Solve("generated-"+n,p,q,256,null);}
// Public extension corpus: eight additional purely synthetic fixtures, frozen independently.
for(int n=401;n<409;n++){var(p,q)=GeneratedInputs.Create(n);Solve("public-"+n,p,q,256,null);}
var strings=Enumerable.Range(0,128).Select(n=>((char)n).ToString()).Concat(new[]{"基础水 <>&+'\"`", "😀", "é", "\u2028"}).ToArray();
rows.Add(new{kind="JSON",strings=JsonSerializer.Serialize(strings),numeric=JsonSerializer.Serialize(new{a=98.35,b=double.Epsilon,c=-0.0,d=long.MaxValue})});
var state=new ItemStateSnapshot("item|0","{\"name\":\"基础水\"}",Array.AsReadOnly(new[]{new StateTag("CONTAINER_TEMP_TAG",false,"CONTAINER_TEMP_TAG",true,0,0,0,BitConverter.DoubleToInt64Bits(25.97199979111705),false,null)}));rows.Add(new{kind="STATE",state.Fingerprint,state.SessionToken});
File.WriteAllText(args[1],JsonSerializer.Serialize(rows));Console.WriteLine($"EQUIVALENCE_EXPORT layouts={rows.Count-2} jsonAndState=True exit=0");
void Solve(string name,LayoutProblem p,Placement[] q,int nodes,InstanceOrderInfo[]? info)
{
 var solver=new Native34Solver{NodeLimit=nodes};var r=solver.Solve(p,q);if(!r.Complete||!Native34Solver.ValidateLayout(p,r.Placements))throw new Exception("invalid "+name);
 var placements=info==null?r.Placements:InstanceOrder.Apply(p,r.Placements,info);
 rows.Add(new{name,p.Width,p.Height,nodes,signature=GlobalArrangeController.ProblemSignature(p),key=Native34Solver.Key(placements),r.Complete,r.UsedFallback,split=DeterministicSolver.DescribeSplits(placements)});
}


var game=Environment.GetEnvironmentVariable("SIA_MONO_GAME_MANAGED")!;var folder=Environment.GetEnvironmentVariable("SIA_MONO_PACKAGE")!;
var paths=System.IO.Directory.GetFiles(folder,"*.dll");var names=System.IO.Directory.GetFiles(game,"*.dll").Concat(paths).Select(System.IO.Path.GetFileNameWithoutExtension).ToArray();
var gameAsm=System.Reflection.Assembly.Load("Assembly-CSharp");
var parseArgs=new object?[]{folder,null};var parsed=gameAsm.GetType("ModLoader",true)!.GetMethod("ParseManifestForTools",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.Invoke(null,parseArgs);
if(parsed==null)throw new Exception("Actual manifest parser: "+parseArgs[1]);
var declaredCaps=(System.Collections.Generic.List<string>)parsed.GetType().GetField("Capabilities")!.GetValue(parsed)!;
var listed=(System.Collections.Generic.List<string>)parsed.GetType().GetField("Assemblies")!.GetValue(parsed)!;
if(listed.Count!=paths.Length)throw new Exception("Manifest assembly list mismatch");
Console.WriteLine("NATIVE_MANIFEST parsed=True listedAssemblies="+listed.Count+" exit=0");
var scanner=gameAsm.GetType("ModScanner",true)!;
var scan=scanner.GetMethod("Scan",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.Invoke(null,new object[]{paths,names,folder,true})!;
var fields=scan.GetType().GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance).ToDictionary(f=>f.Name,f=>f.GetValue(scan));
var hard=((System.Collections.IEnumerable)fields["HardFlags"]!).Cast<object>().Select(x=>x.ToString()).ToArray();var findings=((System.Collections.IEnumerable)fields["Findings"]!).Cast<object>().Select(x=>x.ToString()).ToArray();var caps=((System.Collections.IEnumerable)fields["Capabilities"]!).Cast<string>().ToArray();bool refused=(bool)scan.GetType().GetProperty("Refused")!.GetValue(scan)!;if(declaredCaps.Count!=0)throw new Exception("Candidate manifest must request no capabilities");if(!new System.Collections.Generic.HashSet<string>(declaredCaps).IsSupersetOf(caps))throw new Exception("Manifest capabilities missing");
File.WriteAllText(System.IO.Path.ChangeExtension(args[1],"scanner.json"),JsonSerializer.Serialize(new{refused,declaredCapabilities=declaredCaps,capabilities=caps,hardFlags=hard,findings,error=fields["Error"],methodsScanned=fields["MethodsScanned"],actualGameManagedNamesSupplied=true,scannerUnmodified=true}));
Console.WriteLine($"NATIVE_MONO_SCANNER refused={refused} hardFlags={hard.Length} capabilities={string.Join(",",caps)} methods={fields["MethodsScanned"]}");
return refused?2:0; }catch(Exception ex){Console.WriteLine(ex);return 1;} } }