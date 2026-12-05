using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace SerialAssistant.Properties
{
    /// <summary>
    /// 用户配置读写，文件结构与原程序一致，位置规则也一致：
    /// %LOCALAPPDATA%\<产品名>\<exe文件名>_Url_&lt;exe路径哈希&gt;\&lt;AssemblyVersion&gt;\user.config
    /// 不依赖 exe.config，保持单文件 exe。
    /// </summary>
    public static class UserConfig
    {
        /// <summary>配置节名。</summary>
        public const string SectionName = "SerialAssistant.Properties.Settings";

        private const string Base32Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

        private static readonly string[] Keys = { "sendText", "clcInterval", "clcSendText", "clcSendEnable", "conditionSendText", "conditionSendEnable", "isShowTimeWithDate", "reciveTimeoutMs", "enableFrameHeader", "frameHeaders",
            "customCheckWidth", "customCheckPoly", "customCheckInit", "customCheckXorout", "customCheckRefin", "customCheckRefout", "customCheckSkip", "customCheckBigEndian" };

        /// <summary>产品名，取 AssemblyProduct（原程序即“五味子串口调试助手”）。</summary>
        private static string GetProductName()
        {
            Assembly asm = Assembly.GetExecutingAssembly();

            foreach (Attribute attr in asm.GetCustomAttributes(typeof(AssemblyProductAttribute), false))
            {
                string product = ((AssemblyProductAttribute)attr).Product;
                if (!string.IsNullOrEmpty(product)) return product;
            }
            return asm.GetName().Name;
        }

        /// <summary>由 exe 完整路径算出 32 位小写哈希，规则同 .NET 的 user.config 目录。</summary>
        private static string GetPathHash(string exePath)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] data = sha.ComputeHash(Encoding.UTF8.GetBytes(exePath.ToLowerInvariant()));
                StringBuilder result = new StringBuilder();
                int bits = 0;
                int value = 0;
                foreach (byte b in data)
                {
                    value = (value << 8) | b;
                    bits += 8;
                    while (bits >= 5)
                    {
                        bits -= 5;
                        result.Append(Base32Alphabet[(value >> bits) & 0x1F]);
                    }
                }
                if (bits > 0) result.Append(Base32Alphabet[(value << (5 - bits)) & 0x1F]);
                return result.ToString();
            }
        }

        /// <summary>user.config 的完整路径。</summary>
        public static string GetConfigPath()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string exePath = asm.Location;
            string version = asm.GetName().Version.ToString();
            string exeName = Path.GetFileName(exePath);

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                GetProductName(),
                exeName + "_Url_" + GetPathHash(exePath),
                version,
                "user.config");
        }

        /// <summary>读取全部设置项；文件不存在时返回空字典。</summary>
        public static Dictionary<string, string> Load()
        {
            Dictionary<string, string> result = new Dictionary<string, string>();

            string path = GetConfigPath();
            if (!File.Exists(path)) return result;

            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(path);

                XmlNodeList nodes = doc.SelectNodes("//*[local-name()='setting']");
                if (nodes != null)
                {
                    foreach (XmlNode node in nodes)
                    {
                        string name = null;
                        foreach (XmlAttribute attr in node.Attributes)
                        {
                            if (attr.Name == "name") name = attr.Value;
                        }
                        if (string.IsNullOrEmpty(name)) continue;

                        XmlNode valueNode = node.SelectSingleNode("*[local-name()='value']");
                        result[name] = valueNode == null ? "" : valueNode.InnerText;
                    }
                }
            }
            catch (Exception)
            {
                return result;
            }

            return result;
        }

        /// <summary>按原程序的文件结构写出 user.config。</summary>
        public static void Save(Dictionary<string, string> values)
        {
            string path = GetConfigPath();

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                XmlWriterSettings settings = new XmlWriterSettings();
                settings.Indent = true;
                settings.IndentChars = "    ";
                settings.Encoding = new UTF8Encoding(false);
                settings.NewLineChars = "\r\n";

                using (XmlWriter writer = XmlWriter.Create(path, settings))
                {
                    writer.WriteStartDocument();
                    writer.WriteStartElement("configuration");

                    writer.WriteStartElement("configSections");
                    writer.WriteStartElement("sectionGroup");
                    writer.WriteAttributeString("name", "userSettings");
                    writer.WriteAttributeString("type", "System.Configuration.UserSettingsGroup, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                    writer.WriteStartElement("section");
                    writer.WriteAttributeString("name", SectionName);
                    writer.WriteAttributeString("type", "System.Configuration.ClientSettingsSection, System, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                    writer.WriteAttributeString("allowExeDefinition", "MachineToLocalUser");
                    writer.WriteAttributeString("requirePermission", "false");
                    writer.WriteEndElement();
                    writer.WriteEndElement();
                    writer.WriteEndElement();

                    writer.WriteStartElement("userSettings");
                    writer.WriteStartElement(SectionName);

                    foreach (string key in Keys)
                    {
                        string value = values.ContainsKey(key) ? values[key] : "";
                        writer.WriteStartElement("setting");
                        writer.WriteAttributeString("name", key);
                        writer.WriteAttributeString("serializeAs", "String");
                        writer.WriteStartElement("value");
                        if (!string.IsNullOrEmpty(value)) writer.WriteString(value);
                        writer.WriteEndElement();
                        writer.WriteEndElement();
                    }

                    writer.WriteEndElement();
                    writer.WriteEndElement();
                    writer.WriteEndDocument();
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
