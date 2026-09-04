var builder = DistributedApplication.CreateBuilder(args);

var rabbitMQUsername = builder.AddParameter("rabbitmq-username", "guest");
var rabbitMQPassword = builder.AddParameter("rabbitmq-password", "guest", secret: true);

var rabbitmq = builder.AddRabbitMQ("rabbitmq", rabbitMQUsername, rabbitMQPassword)
    .WithManagementPlugin();

var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator(azurite => azurite.WithDataVolume());

var blobs = storage.AddBlobs("blobs");

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume();

var recordingDb = postgres.AddDatabase("RecordingDb");
var clinicalDocumentationDb = postgres.AddDatabase("ClinicalDocumentationDb");

var recordingGrpc = builder.AddProject<Projects.RecordingGrpcService_Grpc>("recordinggrpcservice")
    .WithReference(recordingDb)
    .WaitFor(recordingDb);

var clinicalGrpc = builder.AddProject<Projects.ClinicalGrpcService_Grpc>("clinicalgrpcservice")
    .WithReference(clinicalDocumentationDb)
    .WaitFor(clinicalDocumentationDb);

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
    .WaitFor(physicianWorker);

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
    .WaitFor(speechTranscriptWorker)
    .WaitFor(physicianWorker)
    .WaitFor(wavConversionWorker);

builder.Build().Run();
