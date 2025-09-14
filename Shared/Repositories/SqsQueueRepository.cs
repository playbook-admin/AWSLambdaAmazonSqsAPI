using Amazon;
using Amazon.SQS;
using Amazon.SQS.Model;
using Shared.Interfaces;
using Shared.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Shared.Repositories;

public class SqsQueueRepository : IClientQueueRepository, IServerQueueRepository
{
    private readonly IAmazonSQS _sqs;
    private readonly string _clientQueueUrl;
    private readonly string _serverQueueUrl;
    
    // Lock mechanism per correlationId
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();
    public SqsQueueRepository(string clientQueueUrl, string serverQueueUrl, string region)
    {
        _clientQueueUrl = clientQueueUrl;
        _serverQueueUrl = serverQueueUrl;

        // Fungerar både lokalt och i Lambda
        _sqs = new AmazonSQSClient(RegionEndpoint.GetBySystemName(region));
    }

    public async Task PurgeQueuesAsync()
    {
        try
        {
            await _sqs.PurgeQueueAsync(new PurgeQueueRequest { QueueUrl = _clientQueueUrl });
            Console.WriteLine($"Purged client queue: {_clientQueueUrl}");

            await _sqs.PurgeQueueAsync(new PurgeQueueRequest { QueueUrl = _serverQueueUrl });
            Console.WriteLine($"Purged server queue: {_serverQueueUrl}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to purge queues: {ex.Message}");
        }
    }


    // ----- Client side -----
    public async Task<int> AddClientQueueItemAsync(QueueEntity entity)
    {
        var body = JsonSerializer.Serialize(entity);
        var request = new SendMessageRequest
        {
            QueueUrl = _clientQueueUrl, // Ny URL som slutar på .fifo
            MessageBody = body,
            MessageGroupId = entity.CorrelationId.ToString(), // OBLIGATORISK för FIFO
            MessageDeduplicationId = Guid.NewGuid().ToString(), // För att undvika dubbletter
            MessageAttributes = new Dictionary<string, MessageAttributeValue>
            {
                ["CorrelationId"] = new MessageAttributeValue
                {
                    DataType = "String",
                    StringValue = entity.CorrelationId.ToString()
                }
            }
        };

        Console.WriteLine($"Sending message to client queue: {body}");
        try
        {
            await _sqs.SendMessageAsync(request);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error sending message: {ex.Message}");
            return 0;
        }
        return 1;
    }

    public async Task<QueueEntity?> GetMessageFromServerByCorrelationIdAsync(Guid expectedCorrelationId)
    {
        var request = new ReceiveMessageRequest
        {
            QueueUrl = _serverQueueUrl,
            MaxNumberOfMessages = 1,
            WaitTimeSeconds = 10, 
            MessageAttributeNames = new List<string> { "All" }
        };

        try
        {
            var response = await _sqs.ReceiveMessageAsync(request);

            if (response.Messages == null || response.Messages.Count == 0)
                return null;

            var msg = response.Messages.First();

            // Deserialize
            var entity = JsonSerializer.Deserialize<QueueEntity>(msg.Body);

            // Hämta CorrelationId om det finns
            if (msg.MessageAttributes.TryGetValue("CorrelationId", out var attr) &&
                Guid.TryParse(attr.StringValue, out var correlationId))
            {
                expectedCorrelationId = correlationId;
            }

            // Ta bort meddelandet - det är processat
            await _sqs.DeleteMessageAsync(_serverQueueUrl, msg.ReceiptHandle);

            return entity;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error receiving message: {ex.Message}");
            return null;
        }
    }

    // ----- Server side -----
    public async Task<int> AddServerQueueItemAsync(QueueEntity entity)
    {
        var body = JsonSerializer.Serialize(entity);
        var request = new SendMessageRequest
        {
            QueueUrl = _serverQueueUrl, // Ny URL som slutar på .fifo
            MessageBody = body,
            MessageGroupId = entity.CorrelationId.ToString(), // OBLIGATORISK för FIFO
            MessageDeduplicationId = Guid.NewGuid().ToString(), // För att undvika dubbletter
            MessageAttributes = new Dictionary<string, MessageAttributeValue>
            {
                ["CorrelationId"] = new MessageAttributeValue
                {
                    DataType = "String",
                    StringValue = entity.CorrelationId.ToString()
                }
            }
        };

        Console.WriteLine($"Sending message to server queue: {body}");
        try
        {
            await _sqs.SendMessageAsync(request);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error sending message: {ex.Message}");
            return 0;
        }
        return 1;
    }

    public async Task<QueueEntity?> GetMessageFromClientQueueAsync()
    {
        var request = new ReceiveMessageRequest
        {
            QueueUrl = _clientQueueUrl, // .fifo URL
            MaxNumberOfMessages = 1,    // Point-to-point = ett meddelande åt gången
            WaitTimeSeconds = 20,       // Long polling
            MessageAttributeNames = new List<string> { "All" }
        };

        try
        {
            var response = await _sqs.ReceiveMessageAsync(request);

            if (response.Messages == null || response.Messages.Count == 0)
                return null;

            var msg = response.Messages.First();

            // Deserialize
            var entity = JsonSerializer.Deserialize<QueueEntity>(msg.Body);

            // Hämta CorrelationId om det finns
            if (msg.MessageAttributes.TryGetValue("CorrelationId", out var attr) &&
                Guid.TryParse(attr.StringValue, out var correlationId))
            {
                entity.CorrelationId = correlationId;
            }

            // Ta bort meddelandet - det är processat
            await _sqs.DeleteMessageAsync(_clientQueueUrl, msg.ReceiptHandle);

            return entity;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error receiving message: {ex.Message}");
            return null;
        }
    }
}
