using System.Reflection;

#if SETUP
[assembly: AssemblyTitle(nondara.Brand.Name + " " + nondara.Brand.EnglishName + " 安装程序")]
[assembly: AssemblyDescription("未央 Windows 安装程序")]
#else
[assembly: AssemblyTitle(nondara.Brand.Name + " " + nondara.Brand.EnglishName)]
[assembly: AssemblyDescription("Windows 桌面任务倒计时与课程表")]
#endif
[assembly: AssemblyProduct(nondara.Brand.Name)]
[assembly: AssemblyCompany(nondara.Brand.Author)]
[assembly: AssemblyCopyright("© 2026 " + nondara.Brand.Author)]
[assembly: AssemblyVersion(nondara.Brand.Version + ".0")]
[assembly: AssemblyFileVersion(nondara.Brand.Version + ".0")]
[assembly: AssemblyInformationalVersion(nondara.Brand.Version)]

namespace nondara
{
    internal static class Brand
    {
        internal const string Name = "未央";
        internal const string EnglishName = "nondara";
        internal const string Author = "冬夏ir";
        internal const string Version = "1.0.3";
        internal const string Pet = "叶子";
    }
}
