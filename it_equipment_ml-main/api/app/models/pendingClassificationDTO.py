from pydantic import BaseModel

class PendingClassificationDTO(BaseModel):
    inference_id: str