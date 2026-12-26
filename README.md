![.NET Core Build and Test](https://github.com/Cingulara/openrmf-msg-template/workflows/.NET%20Core%20Build%20and%20Test/badge.svg)

# openrmf-msg-checklist
Messaging service to respond to internal API requests to receive artifact and template information using a NATS Request/Reply scenario.
* openrmf.template.read

## Running the NATS docker images
* docker run --rm --name nats-main -p 4222:4222 -p 6222:6222 -p 8222:8222 nats:2.15.4-alpine3.25
* this is the default and lets you run a NATS server version 2.x (as of 12/2026)
* just runs in memory and no streaming (that is separate)

## What is required
* .NET 10.x
* running `dotnet add package NATS.Net` to add the package
* dotnet restore to pull in all required libraries
* The C# NATS.Net library 
* Set `NATSSERVERURL` to the NATS server URL (defaults to `nats://localhost:4222`).
* The `openrmf.template.read` responder accepts UTF-8 requests and replies with the existing compressed, base64-encoded checklist payload.

## Making your local Docker image
* make build
* make docker
* make dockerhub

## creating the database user
* ~/mongodb/bin/mongo 'mongodb://root:myp2ssw0rd@localhost'
* use admin
* db.createUser({ user: "openrmf" , pwd: "openrmf1234!", roles: ["readWriteAnyDatabase"]});
* use openrmftemplate
* db.createCollection("Templates");

## connecting to the database collection straight
~/mongodb/bin/mongo 'mongodb://openrmf:openrmf1234!@localhost/openrmftemplate?authSource=admin'

## List out the Artifacts you have inserted/updated
db.Templates.find();