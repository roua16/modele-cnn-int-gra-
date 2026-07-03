import pickle
import uuid

import aio_pika
import numpy as np
from fastapi import APIRouter, UploadFile
from pydantic import BaseModel
from PIL import Image
from sse_starlette.sse import EventSourceResponse

from app.models.classificationResultDTO import ClassificationResultDTO
from app.models.pendingClassificationDTO import PendingClassificationDTO

from app import bridge
from app.config import settings

router = APIRouter(tags=["predict"])




async def event_generator(inference_id: str):
    while True:
        result = await bridge.redis_client.get(inference_id)

        if result:
            yield {
                "event": "completed",
                "data": result,
            }
            break

        yield {
            "event": "pending",
            "data": "processing",
        }

        await asyncio.sleep(1)

    


@router.post("/", response_model=PendingClassificationDTO, status_code=202)
async def classify(file: UploadFile):
    im = Image.open(file.file)
    image_data = np.array(im)

    inference_id = str(uuid.uuid4())

    await bridge.rabbitmq_channel.default_exchange.publish(
        aio_pika.Message(
            body=pickle.dumps(image_data),
            headers={"inference_id": inference_id},
        ),
        routing_key=settings.rabbitmq_queue,
    )

    return PendingClassificationDTO(inference_id=inference_id)


@router.get(
    "/result/{inference_id}",
    status_code=200,
    response_model=PendingClassificationDTO | ClassificationResultDTO,
)
async def classification_result(inference_id: str):
    return EventSourceResponse(event_generator(inference_id))
