from pydantic import BaseModel

class ClassificationResultDTO(BaseModel):
    predicted_class: str