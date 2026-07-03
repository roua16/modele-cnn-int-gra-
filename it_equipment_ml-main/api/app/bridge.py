import aio_pika
from redis.asyncio import Redis

from app.config import settings

rabbitmq_channel: aio_pika.Channel | None = None
rabbitmq_connection: aio_pika.Connection | None = None
redis_client: Redis | None = None


async def connect_rabbitmq() -> tuple[aio_pika.Connection, aio_pika.Channel]:
    connection = await aio_pika.connect_robust(
        host=settings.rabbitmq_host,
        port=settings.rabbitmq_port,
        login=settings.rabbitmq_user,
        password=settings.rabbitmq_password,
    )
    channel = await connection.channel()
    await channel.declare_queue(settings.rabbitmq_queue, durable=True)
    return connection, channel


async def connect_redis() -> Redis:
    return Redis(
        host=settings.redis_host,
        port=settings.redis_port,
        db=settings.redis_db,
        decode_responses=True,
    )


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
