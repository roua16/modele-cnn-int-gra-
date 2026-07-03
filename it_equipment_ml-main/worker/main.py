import asyncio
import logging
import pickle
import signal

import aio_pika
import numpy as np

from worker import bridge
from worker.config import RABBITMQ_QUEUE
from worker.inference import load_model, predict_from_array

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger("worker")


async def process_message(message: aio_pika.IncomingMessage):
    async with message.process():
        inference_id = message.headers.get("inference_id")
        if not inference_id:
            logger.warning("Received message without inference_id, skipping")
            return

        try:
            arr: np.ndarray = pickle.loads(message.body)
            class_idx, class_name, confidence = predict_from_array(arr)
            await bridge.redis_client.set(inference_id, class_name)
            logger.info("Processed %s -> %s (%s)", inference_id, class_name, confidence)
        except Exception:
            logger.exception("Failed to process message %s", inference_id)


async def consume():
    await bridge.startup()
    load_model()
    logger.info("Worker connected, waiting for messages...")

    queue = await bridge.rabbitmq_channel.declare_queue(RABBITMQ_QUEUE, durable=True)
    await queue.consume(process_message)

    stop = asyncio.Event()

    def _signal_handler():
        stop.set()

    loop = asyncio.get_event_loop()
    for sig in (signal.SIGINT, signal.SIGTERM):
        loop.add_signal_handler(sig, _signal_handler)

    await stop.wait()
    await bridge.shutdown()


def main():
    asyncio.run(consume())


if __name__ == "__main__":
    main()
