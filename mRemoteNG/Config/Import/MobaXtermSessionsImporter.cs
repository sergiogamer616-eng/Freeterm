using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using mRemoteNG.App;
using mRemoteNG.Config.Serializers.MiscSerializers;
using mRemoteNG.Container;
using mRemoteNG.Messages;
using mRemoteNG.Tree;

namespace mRemoteNG.Config.Import
{
    /// <summary>Imports a MobaXterm session export (<c>.mxtsessions</c>).</summary>
    [SupportedOSPlatform("windows")]
    public class MobaXtermSessionsImporter : IConnectionImporter<string>
    {
        public void Import(string fileName, ContainerInfo destinationContainer)
        {
            if (fileName == null)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, "Unable to import file. File path is null.");
                return;
            }

            if (!File.Exists(fileName))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"Unable to import file. File does not exist. Path: {fileName}");
                return;
            }

            MobaXtermSessionsDeserializer deserializer = new();
            ConnectionTreeModel connectionTreeModel = deserializer.Deserialize(ReadText(fileName));

            ContainerInfo rootImportContainer = new() { Name = Path.GetFileNameWithoutExtension(fileName) };
            rootImportContainer.AddChildRange(connectionTreeModel.RootNodes.First().Children.ToArray());
            destinationContainer.AddChild(rootImportContainer);

            if (deserializer.SkippedSessions.Count > 0)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    $"MobaXterm import: {deserializer.SkippedSessions.Count} session(s) of a type Freeterm does not support yet were left out: {string.Join(", ", deserializer.SkippedSessions)}");
            }
        }

        // MobaXterm writes the export in the system's ANSI code page; newer builds may write UTF-8.
        internal static string ReadText(string fileName)
        {
            byte[] bytes = File.ReadAllBytes(fileName);
            try
            {
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Latin1.GetString(bytes);
            }
        }
    }
}
