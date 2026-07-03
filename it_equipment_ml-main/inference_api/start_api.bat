@echo off
cd /d "%~dp0"
echo Starting IT Equipment CNN Inference API on http://localhost:3000
echo.
python -m uvicorn main:app --host 0.0.0.0 --port 3000 --reload
pause
