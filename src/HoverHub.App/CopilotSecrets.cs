using System.Runtime.InteropServices;
using System.Text;

namespace HoverHub.App;

internal interface ICopilotSecrets { string? Read(); void Save(string secret); void Delete(); }
internal sealed class CopilotSecrets : ICopilotSecrets
{
    private readonly string Target;
    internal CopilotSecrets(string target="HoverHub/DeepSeek/Copilot") { Target=target; }
    public string? Read()
    {
        if(!CredReadW(Target,1,0,out nint value)) return null;
        try { var c=Marshal.PtrToStructure<Credential>(value); return c.Size is >0 and <=4096 ? Marshal.PtrToStringUni(c.Blob,(int)c.Size/2) : null; }
        finally { CredFree(value); }
    }
    public void Save(string secret)
    {
        if(secret.Length is <1 or >512 || secret.Any(char.IsControl)) throw new ArgumentException("Key 长度或格式无效。");
        byte[] bytes=Encoding.Unicode.GetBytes(secret); nint blob=Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes,0,blob,bytes.Length);
            var c=new Credential { Type=1,Target=Target,Size=(uint)bytes.Length,Blob=blob,Persist=2,UserName="HoverHub" };
            if(!CredWriteW(ref c,0)) throw new InvalidOperationException("Windows 凭据保存失败。");
        }
        finally { Marshal.Copy(new byte[bytes.Length],0,blob,bytes.Length); Marshal.FreeHGlobal(blob); Array.Clear(bytes); }
    }
    public void Delete()=>CredDeleteW(Target,1,0);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] private struct Credential
    { public uint Flags,Type; public string? Target,Comment; public System.Runtime.InteropServices.ComTypes.FILETIME Written; public uint Size; public nint Blob; public uint Persist,Attributes; public nint Attribute; public string? Alias,UserName; }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool CredReadW(string target,uint type,uint flags,out nint value);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool CredWriteW(ref Credential value,uint flags);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)] private static extern bool CredDeleteW(string target,uint type,uint flags);
    [DllImport("advapi32.dll")] private static extern void CredFree(nint value);
}
internal sealed class MemoryCopilotSecrets : ICopilotSecrets
{ private string? value; public string? Read()=>value; public void Save(string secret)=>value=secret; public void Delete()=>value=null; }
