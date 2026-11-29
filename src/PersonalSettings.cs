using System.IO;
using BepInEx.Configuration;

namespace NsgpWheel {
internal sealed class PersonalSettings {
    readonly ConfigFile active, defaults;
    internal PersonalSettings(ConfigFile active) {
        this.active=active;
        string path=Path.ChangeExtension(active.ConfigFilePath,"defaults");
        if(!File.Exists(path)) {
            if(File.Exists(active.ConfigFilePath)) File.Copy(active.ConfigFilePath,path);
            else using(File.Create(path)) {}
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
