FROM python:3.12-slim-bookworm

# MultiServer skips ModuleUpdate; the world and multidata are mounted at runtime.
ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    SKIP_REQUIREMENTS_UPDATE=1

WORKDIR /ap

RUN pip install --no-cache-dir \
    "setuptools<81" \
    colorama==0.4.6 \
    websockets==13.1 \
    jellyfish==1.2.1 \
    jinja2==3.1.6 \
    schema==0.7.8 \
    platformdirs==4.10.1 \
    orjson==3.11.7 \
    pathspec==1.0.4 \
    certifi==2026.2.25 \
    PyYAML==6.0.3 \
    typing_extensions==4.15.0 \
    bsdiff4==1.2.6

# Override the command with the mounted multidata path, for example:
#   docker run ... bbee-ap-server:0.6.8 \
#     /multidata/seed.archipelago --host 0.0.0.0 --port 38281 --disable_save
ENTRYPOINT ["python", "MultiServer.py"]
