using System.IO;
using System.Linq;
using BepInEx.Configuration;

namespace NsgpWheel {
internal sealed class PersonalSettings {
    readonly ConfigFile active, defaults;
    internal PersonalSettings(ConfigFile active) {
        this.active=active;
        string path=Path.ChangeExtension(active.ConfigFilePath,"defaults");
        if(!File.Exists(path)) {
            bool hasSettings=File.Exists(active.ConfigFilePath) && File.ReadLines(active.ConfigFilePath)
                .Any(line=>line.TrimStart().StartsWith("["));
            if(hasSettings) File.Copy(active.ConfigFilePath,path);
            else {
                using(var source=typeof(PersonalSettings).Assembly.GetManifestResourceStream("NsgpWheel.factory-defaults.cfg"))
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                    source.CopyTo(output);
            }
        }
        defaults=new ConfigFile(path,false) { SaveOnConfigSet=false };
    }
    internal ConfigEntry<T> Bind<T>(string section,string key,T fallback,string help) =>
        Bind(section,key,fallback,new ConfigDescription(help));
    internal ConfigEntry<T> Bind<T>(string section,string key,T fallback,ConfigDescription description) {
        var saved=defaults.Bind(section,key,fallback,description);
        return active.Bind(section,key,saved.Value,description);
    }
}
}
