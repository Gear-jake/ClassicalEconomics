#!/usr/bin/env bash
curl -sS -X POST http://127.0.0.1:3080/memory-evolve/memory-sync/global-sync -H "Content-Type: application/json" -d '{"push":true}'
