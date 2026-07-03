import aio_pika
from redis.asyncio import Redis

from worker.config import (
    RABBITMQ_HOST,
    RABBITMQ_PASSWORD,
    RABBITMQ_PORT,
    RABBITMQ_QUEUE,
    RABBITMQ_USER,
    REDIS_DB,
    REDIS_HOST,
    REDIS_PORT,
)

rabbitmq_channel: aio_pika.Channel | None = None
rabbitmq_connection: aio_pika.Connection | None = None
redis_client: Redis | None = None


async def connect_rabbitmq() -> tuple[aio_pika.Connection, aio_pika.Channel]:
    connection = await aio_pika.connect_robust(
        host=RABBITMQ_HOST,
        port=RABBITMQ_PORT,
        login=RABBITMQ_USER,
        password=RABBITMQ_PASSWORD,
    )
    channel = await connection.channel()
    await channel.declare_queue(RABBITMQ_QUEUE, durable=True)
    return connection, channel


async def connect_redis() -> Redis:
    return Redis(host=REDIS_HOST, port=REDIS_PORT, db=REDIS_DB)


async def startup():
    global rabbitmq_connection, rabbitmq_channel, redis_client
    rabbitmq_connection, rabbitmq_channel = await connect_rabbitmq()
    redis_client = await connect_redis()


async def shutdown():
    global rabbitmq_connection, rabbitmq_channel, redis_client
    if rabbitmq_channel:
        await rabbitmq_channel.close()
    if rabbitmq_connection:
        await rabbitmq_connection.close()
    if redis_client:
        await redis_client.close()
    rabbitmq_channel = None
    rabbitmq_connection = None
    redis_client = None