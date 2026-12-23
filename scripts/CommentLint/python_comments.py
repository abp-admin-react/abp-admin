import json
import sys
import tokenize
from pathlib import Path


root, manifest = map(Path, sys.argv[1:])
comments = []
for path in json.loads(manifest.read_text(encoding="utf-8")):
    with (root / path).open("rb") as source:
        for token in tokenize.tokenize(source.readline):
            if token.type == tokenize.COMMENT:
                line, column = token.start
                comments.append([path, line, column + 1, token.string])
print(json.dumps(comments))
