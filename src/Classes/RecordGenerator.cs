using System;
using System.Collections.Generic;
using MongoDB.Driver;
using NATS.Net;
using NATS.Client.Core;
using System.Threading.Tasks;
using System.Threading;
using NLog;
 
namespace openrmf_msg_template.Classes
{
    public static class RecordGenerator
    {
        private static readonly Logger Logger = LogManager.GetLogger("openrmf_msg_template");
        #region MongoDB Setup
        public static MongoClientSettings GetMongoDBSettings(string dbConnectionString)
        {
            MongoClientSettings mongoSettings = MongoClientSettings.FromConnectionString(dbConnectionString);
            mongoSettings.MinConnectionPoolSize = 10;
            mongoSettings.MaxConnectionPoolSize = 50;
            mongoSettings.ConnectTimeout = TimeSpan.FromSeconds(10);
            mongoSettings.ServerSelectionTimeout = TimeSpan.FromSeconds(30);
            mongoSettings.SocketTimeout = TimeSpan.FromSeconds(60);
            mongoSettings.MaxConnectionIdleTime = TimeSpan.FromMinutes(10);
            mongoSettings.MaxConnectionLifeTime = TimeSpan.FromMinutes(30);
            mongoSettings.WaitQueueTimeout = TimeSpan.FromSeconds(30);
            mongoSettings.ApplicationName = "openrmf-msg-report";
            return mongoSettings;
        }
        #endregion

        #region NATS Setup
        // add the options for the server, reconnecting, and the handler events
        public static NatsOpts GetNATSOptions()
        {
            var opts = new NatsOpts
            {
                Url = Environment.GetEnvironmentVariable("NATSSERVERURL") ?? NatsOpts.Default.Url,
                // Keep trying to reconnect forever
                MaxReconnectRetry = -1,
                ReconnectWaitMin = TimeSpan.FromSeconds(1),
                ReconnectWaitMax = TimeSpan.FromSeconds(1),
                ReconnectJitter = TimeSpan.Zero,
                Name = "openrmf-msg-template"
            };

            return opts;
        }

        public static NatsClient GetNATSClient() {
            NatsClient natsClient = new NatsClient(GetNATSOptions());
            var connection = natsClient.Connection;
            var hasConnected = 0;

            connection.ServerError += async (sender, args) =>
            {
                Logger.Error("NATS server error: {0}", args.Error);
                await Task.CompletedTask;
            };

            connection.ConnectionOpened += async (sender, args) =>
            {
                var eventName = Interlocked.Exchange(ref hasConnected, 1) == 0
                    ? "Connection opened"
                    : "Connection reconnected";
                Logger.Info("NATS {0}: {1}", eventName, args);
                await Task.CompletedTask;
            };

            connection.ConnectionDisconnected += async (sender, args) =>
            {
                Logger.Info("NATS connection disconnected: {0}", args);
                await Task.CompletedTask;
            };

            connection.ReconnectFailed += async (sender, args) =>
            {
                Logger.Warn("NATS reconnect attempt failed: {0}", args);
                await Task.CompletedTask;
            };

            connection.MessageDropped += async (sender, args) =>
            {
                Logger.Error("NATS message dropped: {0}", args);
                await Task.CompletedTask;
            };
            return natsClient;
        }
        #endregion

        #region Utility Functions
        public static string GetDictionaryValue(Dictionary<string, string> valuePairs, string key, string defaultValue = "") {
            if (valuePairs.ContainsKey(key) && !string.IsNullOrEmpty(valuePairs[key]))
                return valuePairs[key];
            else 
                return defaultValue;
        }
        #endregion
    }
}