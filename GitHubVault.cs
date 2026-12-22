namespace SkillManager;

// A generic credential owned by this installation. Never read Git, gh or browser credentials.
sealed class GitHubVault(string directory,string service="GitHub") {
    readonly string target="SkillManager:"+service+":"+Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant())))[..24];
    [StructLayout(LayoutKind.Sequential)]
    struct Credential{
        public uint Flags,Type;
        public IntPtr Target,Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written;
        public uint Size;
        public IntPtr Blob;
        public uint Persist,Count;
        public IntPtr Attributes,Alias,User;
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CredReadW(string name,uint type,uint flags,out IntPtr value);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CredWriteW(ref Credential value,uint flags);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CredDeleteW(string name,uint type,uint flags);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr value);
    static Exception Problem()=>new IOException(T("无法访问 Windows 凭据管理器。请检查当前用户权限或使用仅本次登录。","Cannot access Windows Credential Manager. Check permissions or try session-only login."));
    public (string user,string key) Load(){
        if(!CredReadW(target,1,0,out var ptr)){
            if(Marshal.GetLastWin32Error()==1168)return ("","");
            throw Problem();
        }
        try{
            var c=Marshal.PtrToStructure<Credential>(ptr);
            if(c.Size is 0 or >2560||c.Blob==IntPtr.Zero)throw Problem();
            return (Marshal.PtrToStringUni(c.User)??"",Marshal.PtrToStringUni(c.Blob,(int)c.Size/2)??"");
        }finally{CredFree(ptr);}
    }
    public void Store(string user,string key){
        var c=new Credential{Type=1,Persist=2,Size=(uint)key.Length*2};
        try{
            c.Target=Marshal.StringToCoTaskMemUni(target);
            c.User=Marshal.StringToCoTaskMemUni(user);
            c.Blob=Marshal.StringToCoTaskMemUni(key);
            if(!CredWriteW(ref c,0))throw Problem();
        }finally{
            Marshal.FreeCoTaskMem(c.Target);Marshal.FreeCoTaskMem(c.User);
            if(c.Blob!=IntPtr.Zero)Marshal.ZeroFreeCoTaskMemUnicode(c.Blob);
        }
    }
    public void Clear(){
        if(!CredDeleteW(target,1,0)&&Marshal.GetLastWin32Error()!=1168)throw Problem();
    }
}
