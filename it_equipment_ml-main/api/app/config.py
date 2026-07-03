from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_file=".env", env_file_encoding="utf-8")

    app_name: str = "FastAPI Boilerplate"
    debug: bool = False
    cors_origins: list[str] = ["*"]

    rabbitmq_host: str = "localhost"
    rabbitmq_port: int = 5672
    rabbitmq_user: str = "app"
    rabbitmq_password: str = "app123"
    rabbitmq_queue: str = "mnist_inference_queue"

    redis_host: str = "localhost"
    redis_port: int = 6379
    redis_db: int = 0


settings = Settings()
