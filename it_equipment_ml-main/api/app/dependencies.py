from collections.abc import Generator

from fastapi import Depends, FastAPI, Request


def get_request_id(request: Request) -> str:
    return request.headers.get("X-Request-ID", "")


def get_app(request: Request) -> FastAPI:
    return request.app
