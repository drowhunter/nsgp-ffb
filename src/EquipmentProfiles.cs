using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using BepInEx.Configuration;

namespace NsgpWheel {
internal sealed class EquipmentProfiles {
    readonly ConfigFile config;
    readonly ConfigEntry<string> selection;
    readonly string directory;
    internal string Selected => selection.Value;
    internal string[] Names { get; private set; } = new string[0];

    internal EquipmentProfiles(ConfigFile config) {
        this.config=config;
        directory=Path.Combine(Path.GetDirectoryName(config.ConfigFilePath),"NsgpWheelProfiles");
        selection=config.Bind("Profiles","Selected","","Equipment profile selected in the mod menu.");
    }
    internal void Refresh() {
        Names=Directory.Exists(directory)?Directory.GetFiles(directory,"*.xml")
            .Select(Path.GetFileNameWithoutExtension).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray():new string[0];
    }
    string PathFor(string name) {
        if(string.IsNullOrWhiteSpace(name) || name.Length>60 || name!=name.Trim() || name.EndsWith(".") ||
            name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new ArgumentException("Choose a valid profile name of up to 60 characters.");
        return Path.Combine(directory,name+".xml");
    }
    IEnumerable<ConfigEntryBase> Entries() => config.Keys.Where(k=>k.Section!="Graphics").Select(k=>config[k]).Where(e=>e!=selection);
    internal void Save(string name,bool create) {
        string path=PathFor(name);
        Directory.CreateDirectory(directory);
        if(create && File.Exists(path)) throw new IOException("A profile with that name already exists.");
        if(!create && !File.Exists(path)) throw new IOException("The selected profile no longer exists.");
        string temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var xml=XmlWriter.Create(temp,new XmlWriterSettings {Indent=true})) {
                xml.WriteStartElement("WheelProfile");
                foreach(var entry in Entries()) {
                    xml.WriteStartElement("Setting");
                    xml.WriteAttributeString("section",entry.Definition.Section);
                    xml.WriteAttributeString("key",entry.Definition.Key);
                    xml.WriteString(entry.GetSerializedValue());
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            if(create) File.Move(temp,path); else File.Replace(temp,path,null);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
        selection.Value=name;
        Refresh();
    }
    internal void Load(string name) {
        var doc=new XmlDocument {XmlResolver=null};
        using(var reader=XmlReader.Create(PathFor(name),new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit})) doc.Load(reader);
        if(doc.DocumentElement?.Name!="WheelProfile") throw new InvalidDataException("Invalid equipment profile.");
        var values=new Dictionary<ConfigDefinition,string>();
        foreach(XmlElement item in doc.DocumentElement.SelectNodes("Setting"))
            values.Add(new ConfigDefinition(item.GetAttribute("section"),item.GetAttribute("key")),item.InnerText);
        if(values.Count==0) throw new InvalidDataException("Empty equipment profile.");
        var entries=Entries().ToArray();
        var loaded=entries.Select(e=>values.TryGetValue(e.Definition,out var s)?TomlTypeConverter.ConvertToValue(s,e.SettingType):e.DefaultValue).ToArray();
        var previous=entries.Select(e=>e.BoxedValue).ToArray();
        string oldSelection=Selected;
        bool autosave=config.SaveOnConfigSet;
        config.SaveOnConfigSet=false;
        try {
            for(int i=0;i<entries.Length;i++) entries[i].BoxedValue=loaded[i];
            selection.Value=name;
            config.Save();
        } catch {
            for(int i=0;i<entries.Length;i++) entries[i].BoxedValue=previous[i];
            selection.Value=oldSelection;
            throw;
        } finally { config.SaveOnConfigSet=autosave; }
    }
    internal void DeleteSelected() {
        File.Delete(PathFor(Selected));
        selection.Value="";
        Refresh();
    }
}
}
