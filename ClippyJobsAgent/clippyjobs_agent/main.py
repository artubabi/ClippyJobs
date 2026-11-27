from fastapi import FastAPI

from clippyjobs_agent.app import create_app
from clippyjobs_agent.settings import Settings


def create() -> FastAPI:
    return create_app(Settings())
