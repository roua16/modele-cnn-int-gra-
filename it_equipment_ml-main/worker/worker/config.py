import os
from pathlib import Path

import torch

MODEL_PATH = Path(__file__).resolve().parent.parent / "it_equipment_model.pth"
DEVICE = torch.device("cuda" if torch.cuda.is_available() else "cpu")

RABBITMQ_HOST = os.environ.get("RABBITMQ_HOST", "localhost")
RABBITMQ_PORT = int(os.environ.get("RABBITMQ_PORT", "5672"))
RABBITMQ_USER = os.environ.get("RABBITMQ_USER", "app")
RABBITMQ_PASSWORD = os.environ.get("RABBITMQ_PASSWORD", "app123")
RABBITMQ_QUEUE = "mnist_inference_queue"

REDIS_HOST = os.environ.get("REDIS_HOST", "localhost")
REDIS_PORT = int(os.environ.get("REDIS_PORT", "6379"))
REDIS_DB = 0
