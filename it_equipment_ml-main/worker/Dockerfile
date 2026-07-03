FROM pytorch/pytorch:2.6.0-cuda12.6-cudnn9-runtime

WORKDIR /app

COPY pyproject.toml .
COPY worker/ worker/
COPY main.py .

RUN pip install --upgrade pip && \
    pip install --no-cache-dir .

COPY create_dummy_model.py .
RUN python create_dummy_model.py it_equipment_model.pth

CMD ["python", "main.py"]
