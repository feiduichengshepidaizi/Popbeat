using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Reflection;
using System.Diagnostics;

namespace Popbeat {
internal static class Guide {
 internal static Window Make(Window panel){
  Window help;
  using(var st=Assembly.GetExecutingAssembly().GetManifestResourceStream("Guide.xaml"))help=(Window)XamlReader.Load(st);
  help.Owner=panel;
  var address=(TextBox)help.FindName("Address");
  address.PreviewMouseLeftButtonUp+=delegate{address.SelectAll();};
  ((Button)help.FindName("Back")).Click+=delegate{help.Close();};
  ((Button)help.FindName("Unpack")).Click+=delegate{
   try{
    var path=Extract(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Popbeat"));
    Process.Start(new ProcessStartInfo{FileName=path,UseShellExecute=true,Verb="open"});
   }catch(Exception e){ MessageBox.Show(help,e.Message,"未能打开扩展文件夹"); }
  };
  return help;
 }
 internal static void Show(Window panel){Make(panel).ShowDialog();}
 internal static string Extract(string parent){
  var asm=Assembly.GetExecutingAssembly();
  var names=asm.GetManifestResourceNames().Where(n=>n.StartsWith("edge.",StringComparison.Ordinal)).ToArray();
  if(!names.Contains("edge.manifest.json"))throw new InvalidDataException("未打包扩展，请使用完整版。");
  var files=names.ToDictionary(n=>n.Substring(5),n=>{
    using(var stream=asm.GetManifestResourceStream(n))using(var data=new MemoryStream()){stream.CopyTo(data);return data.ToArray();}
  });
  for(int i=0;i<100;i++){
   string target=Path.Combine(parent,"Edge-1.0"+(i==0?"":"-"+i.ToString()));
   if(Directory.Exists(target)){
    var existing=Directory.GetFiles(target);
    if(existing.Length==files.Count && files.All(kv=>{var f=Path.Combine(target,kv.Key);
     return File.Exists(f)&&new FileInfo(f).Length==kv.Value.Length && kv.Value.SequenceEqual(File.ReadAllBytes(f));}))return target;
    continue;
   }
   Directory.CreateDirectory(target);
   foreach(var kv in files){
    using(var file=File.Open(Path.Combine(target,kv.Key),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     file.Write(kv.Value,0,kv.Value.Length);
    }
   }
   return target;
  }
  throw new IOException("扩展目录已满，请移走不用的旧版本。");
 }
}
}
