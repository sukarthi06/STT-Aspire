var builder = DistributedApplication.CreateBuilder(args);

var rabbitMQUsername = builder.AddParameter("rabbitmq-username", "guest");
var rabbitMQPassword = builder.AddParameter("rabbitmq-password", "guest", secret: true);

var rabbitmq = builder.AddRabbitMQ("rabbitmq", rabbitMQUsername, rabbitMQPassword)
    .WithManagementPlugin()
    .WithEndpoint("tcp", e => e.Port = 5672);

var storageTunnel = builder.AddDevTunnel("storage-tunnel", tunnelId: "stt-aspire-storage-dev01")
    .WithAnonymousAccess();

var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator(azurite => azurite
        .WithDataVolume()
        .WithBlobPort(10000));

var blobs = storage.AddBlobs("blobs");

storageTunnel.WithReference(storage.GetEndpoint("blob"));

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithHostPort(5434);

var recordingDb = postgres.AddDatabase("RecordingDb");
var clinicalDocumentationDb = postgres.AddDatabase("ClinicalDocumentationDb");
var authDb = postgres.AddDatabase("AuthDb");

var recordingGrpc = builder.AddProject<Projects.RecordingGrpcService_Grpc>("recordinggrpcservice")
    .WithReference(recordingDb)
    .WaitFor(recordingDb);

var recordingApi = builder.AddProject<Projects.RecordingService_Api>("recordingapi")
    .WithReference(recordingDb)
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WaitFor(recordingGrpc)
    .WaitFor(blobs);

var clinicalGrpc = builder.AddProject<Projects.ClinicalGrpcService_Grpc>("clinicalgrpcservice")
    .WithReference(clinicalDocumentationDb)
    .WaitFor(clinicalDocumentationDb);

var clinicalApi = builder.AddProject<Projects.ClinicalService_Api>("clinicalapi")
    .WithReference(clinicalDocumentationDb)
    .WaitFor(clinicalGrpc);

var physicianNotesOpenAiApiKey = builder.AddParameter("physiciannotes-openai-api-key", secret: true);

var physicianNotes = builder.AddProject<Projects.PhysicianNotes_Api>("physiciannotes")
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("ClinicalGrpcService__Address", clinicalGrpc.GetEndpoint("http"))
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WithEnvironment("OpenAI__ApiKey", physicianNotesOpenAiApiKey)
    .WaitFor(recordingGrpc)
    .WaitFor(clinicalGrpc);

var physicianWorker = builder.AddProject<Projects.PhysicianWorker_Worker>("physicianworker")
    .WithEnvironment("RabbitMQ__Host", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMQ__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMQ__VirtualHost", "/")
    .WithEnvironment("RabbitMQ__Username", rabbitMQUsername)
    .WithEnvironment("RabbitMQ__Password", rabbitMQPassword)
    .WithEnvironment("PhysicianNoteService__Address", physicianNotes.GetEndpoint("http"))
    .WaitFor(rabbitmq)
    .WaitFor(physicianNotes);

var openAiApiKey = builder.AddParameter("openai-api-key", secret: true);

var speechTranscriptWorker = builder.AddProject<Projects.SpeechTranscriptService_Worker>("speechtranscriptworker")
    .WithEnvironment("RabbitMQ__Host", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMQ__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMQ__VirtualHost", "/")
    .WithEnvironment("RabbitMQ__Username", rabbitMQUsername)
    .WithEnvironment("RabbitMQ__Password", rabbitMQPassword)
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WithEnvironment("OpenAI__ApiKey", openAiApiKey)    
    .WaitFor(rabbitmq)
    .WaitFor(recordingGrpc)
    .WaitFor(blobs);

var speakerWorker = builder.AddProject<Projects.SpeakerService_Worker>("speakerworker")
    .WithEnvironment("RabbitMQ__Host", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMQ__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMQ__VirtualHost", "/")
    .WithEnvironment("RabbitMQ__Username", rabbitMQUsername)
    .WithEnvironment("RabbitMQ__Password", rabbitMQPassword)
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WithEnvironment("Azure__StorageEndpoint",
        ReferenceExpression.Create($"{storageTunnel.GetEndpoint(storage, "blob")}/devstoreaccount1/"))
    .WaitFor(rabbitmq)
    .WaitFor(recordingGrpc)
    .WaitFor(blobs)
    .WaitFor(storageTunnel);

var wavConversionWorker = builder.AddProject<Projects.TranscriptService_Worker>("transcriptworker")
    .WithEnvironment("RabbitMQ__Host", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMQ__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMQ__VirtualHost", "/")
    .WithEnvironment("RabbitMQ__Username", rabbitMQUsername)
    .WithEnvironment("RabbitMQ__Password", rabbitMQPassword)
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WaitFor(rabbitmq)
    .WaitFor(recordingGrpc)
    .WaitFor(blobs)
    .WaitFor(speechTranscriptWorker)
    .WaitFor(physicianWorker)
    .WaitFor(speakerWorker);

var wavConverterWorker = builder.AddProject<Projects.WavConverterService_Worker>("wavconverterworker")
    .WithEnvironment("RabbitMQ__Host", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMQ__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMQ__VirtualHost", "/")
    .WithEnvironment("RabbitMQ__Username", rabbitMQUsername)
    .WithEnvironment("RabbitMQ__Password", rabbitMQPassword)
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WaitFor(rabbitmq)
    .WaitFor(recordingGrpc)
    .WaitFor(blobs);

var voiceCaptureApi = builder.AddProject<Projects.VoiceCaptureService_Api>("voicecaptureservice")
    .WithEnvironment("RabbitMQ__Host", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Host))
    .WithEnvironment("RabbitMQ__Port", rabbitmq.Resource.PrimaryEndpoint.Property(EndpointProperty.Port))
    .WithEnvironment("RabbitMQ__VirtualHost", "/")
    .WithEnvironment("RabbitMQ__Username", rabbitMQUsername)
    .WithEnvironment("RabbitMQ__Password", rabbitMQPassword)
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("Azure__StorageConnectionString", blobs)
    .WaitFor(rabbitmq)
    .WaitFor(recordingGrpc)
    .WaitFor(blobs)
    .WaitFor(wavConversionWorker)
    .WaitFor(wavConverterWorker);

var authApi = builder.AddProject<Projects.AuthService_Api>("authservice")
    .WithReference(authDb)
    .WaitFor(authDb)
    .WaitFor(voiceCaptureApi);

var compositionService = builder.AddProject<Projects.CompositionService_Api>("compositionservice")
    .WithEnvironment("RecordingGrpcService__Address", recordingGrpc.GetEndpoint("http"))
    .WithEnvironment("ClinicalGrpcService__Address", clinicalGrpc.GetEndpoint("http"))
    .WaitFor(recordingGrpc)
    .WaitFor(clinicalGrpc);

var apiGateway = builder.AddProject<Projects.Gateway_Api>("apigateway")
    .WithReference(authApi)
    .WithReference(recordingApi)
    .WithReference(clinicalApi)
    .WithReference(physicianNotes)
    .WithReference(voiceCaptureApi)
    .WithReference(compositionService)
    .WaitFor(authApi)
    .WaitFor(recordingApi)
    .WaitFor(clinicalApi)        
    .WaitFor(physicianNotes)
    .WaitFor(voiceCaptureApi)
    .WaitFor(compositionService)
    .WithExternalHttpEndpoints();

builder.Build().Run();
