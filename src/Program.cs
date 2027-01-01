// Copyright (c) Cingulara LLC 2025 and Tutela LLC 2025. All rights reserved.
// Licensed under the GNU GENERAL PUBLIC LICENSE Version 3, 29 June 2007 license. See LICENSE file in the project root for full license information.
using System;
using NATS.Client.Core;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using NLog.Config;
using openrmf_msg_template.Models;
using openrmf_msg_template.Data;
using openrmf_msg_template.Classes;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace openrmf_msg_template
{
    class Program
    {
        static async Task Main(string[] args)
        {
            // Configure MongoDB GUID serialization for legacy compatibility
            BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.CSharpLegacy));
            LogManager.Configuration = new XmlLoggingConfiguration($"{AppContext.BaseDirectory}nlog.config");

            // setup the NLog name
            var logger = LogManager.GetLogger("openrmf_msg_template");
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOGLEVEL"))) // default
                LogManager.Configuration.Variables["logLevel"] = "Warn";
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOGLEVEL"))) {
                switch (Environment.GetEnvironmentVariable("LOGLEVEL"))
                {
                    case "5":
                        LogManager.Configuration.Variables["logLevel"] = "Critical";
                        break;
                    case "4":
                        LogManager.Configuration.Variables["logLevel"] = "Error";
                        break;
                    case "3":
                        LogManager.Configuration.Variables["logLevel"] = "Warn";
                        break;
                    case "2":
                        LogManager.Configuration.Variables["logLevel"] = "Info";
                        break;
                    case "1":
                        LogManager.Configuration.Variables["logLevel"] = "Debug";
                        break;
                    case "0":
                        LogManager.Configuration.Variables["logLevel"] = "Trace";
                        break;
                    default:
                        LogManager.Configuration.Variables["logLevel"] = "Warn";
                        break;
                }
            }
            LogManager.ReconfigExistingLoggers();

            await using var client = RecordGenerator.GetNATSClient();
            using var shutdown = new CancellationTokenSource();
            Console.CancelKeyPress += (sender, eventArgs) =>
            {
                eventArgs.Cancel = true;
                shutdown.Cancel();
            };

            logger.Info("setting up the openRMF template subscription");
            try
            {
                await foreach (var message in client.SubscribeAsync<byte[]>("openrmf.template.read", cancellationToken: shutdown.Token))
                {
                    try
                    {
                        Settings settings = new Settings();
                        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBTYPE")) || Environment.GetEnvironmentVariable("DBTYPE").ToLower() == "mongo") {
                            settings.ConnectionString = Environment.GetEnvironmentVariable("DBCONNECTION");
                            settings.Database = Environment.GetEnvironmentVariable("DB");
                        }
                        await ProcessMessage(message, client, new TemplateRepository(settings), logger);
                    }
                    catch (Exception ex)
                    {
                        logger.Error(ex, "Error retrieving checklist record for template {0}", Encoding.UTF8.GetString(message.Data ?? Array.Empty<byte>()));
                    }
                }
            }
            catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
            {
                logger.Info("NATS subscription stopped");
            }
        }

        internal static async Task ProcessMessage(NatsMsg<byte[]> message, INatsClient client, ITemplateRepository repository, Logger logger)
        {
            message.EnsureSuccess();
            string input = Encoding.UTF8.GetString(message.Data ?? Array.Empty<byte>());
            logger.Info("New NATS subject: {0}", message.Subject);
            logger.Info("New NATS data: {0}", input);

            Template temp = await repository.GetTemplateByTitle(SanitizeString(input));
            if (temp == null)
                temp = await repository.GetTemplateByExactTitle(SanitizeString(input));
            if (temp == null)
                temp = await repository.GetTemplateById(SanitizeFilename(input));
            if (temp == null)
                temp = await repository.GetTemplateByFilename(SanitizeFilename(input));

            string result = "";
            if (temp != null)
                result = temp.rawChecklist.Replace("\\", "\\\\").Replace("\t", "");
            else
                logger.Warn("No template matched the information sent: {0}", SanitizeString(input));

            logger.Info("Sending back compressed Template raw checklist Data");
            await client.PublishAsync(message.ReplyTo, Encoding.UTF8.GetBytes(Compression.CompressString(result)));
        }

        /// <summary>
        /// Strip out acronyms and adjust known string inconsistencies to search by title for templates
        /// </summary>
        /// <param name="title">The title string to sanitize for the template stigType field.</param>
        /// <returns></returns>
            private static string SanitizeString(string title) {
            if (title.EndsWith(" (STIG)"))
                title = title.Replace(" (STIG)", "");
            if (title.IndexOf("- NIWC") > 0) {
                // remove the NIWC Enhanced type of ending
                title = title.Substring(0, title.IndexOf("- NIWC")).Trim();
            }
            return title.Replace("STIG", "Security Technical Implementation Guide").Replace("MS Windows", "Windows")
            .Replace("SCAP Benchmark", "").Replace(" SCAP", "").Replace("Cisco IOS-XE", "Cisco IOS XE").Replace("Cisco NX-OS", "Cisco NX OS")
            .Replace("Cisco IOS-XR", "Cisco IOS XR")
            .Replace("Microsoft Windows", "Windows").Replace("Dot Net", "DotNet").Replace("Microsoft Windows Defender", "Microsoft Defender")
            .Replace("Windows Defender", "Microsoft Defender").Replace("Windows Server 2012 MS", "Windows Server 2012/2012 R2 Member Server")
            .Replace("Windows Firewall with Advanced Security", "Windows Defender Firewall with Advanced Security")
            .Replace("Microsoft Windows Defender Firewall with Advanced Security", "Windows Defender Firewall with Advanced Security")
            .Replace("Microsoft Defender Firewall with Advanced Security", "Windows Defender Firewall with Advanced Security")
            .Replace("Windows Firewall", "Windows Defender Firewall with Advanced Security")
            .Replace("Mozilla Firefox for Windows", "Mozilla Firefox").Replace("Mozilla Firefox for Linux", "Mozilla Firefox")
            .Replace("Mozilla Firefox for Unix", "Mozilla Firefox").Replace("IIS 10.0 Web Server", "IIS 10.0 Server")
            .Replace("IIS 10.0 Web Site", "IIS 10.0 Site").Replace("MS SQL Server", "Microsoft SQL Server")
            .Trim();
        }

        /// <summary>
        /// Strip out extra stuff up to the _Vxxxxx, make sure the next thing is an integer, 
        /// and then do a "starts with filename" type of query
        /// </summary>
        /// <param name="title">The title string to sanitize for the template filename field.</param>
        /// <returns></returns>
        private static string SanitizeFilename(string title) {
            int index = title.IndexOf("_V");
            int releasenumber = 0;
            if (index > 0 && int.TryParse(title.Substring(index+2,1), out releasenumber))
                return title.Substring(0,index); // send back the title up to the _VXRYY part
            // the _V is not near the Release Number, keep looking
            index = title.IndexOf("_V", index+2);
            if (index > 0 && int.TryParse(title.Substring(index+2,1), out releasenumber))
                return title.Substring(0,index);
            // catch all 
            return title.Replace("_Manual-xccdf.xml","");
        }

    }
}
