"""Re-use the desktop app registration already shipped in the public 1.0.3 release."""
import hashlib
from pathlib import Path
import sys

folder = Path(__file__).parent
base = Path(sys.argv[1]).read_bytes()
if hashlib.sha256(base).hexdigest() != '2fcd07381476d1e3439e1e189ef2fe5525e1b91140582e6d63c327958124a329':
    raise ValueError('Expected the published 1.0.3 executable.')
image = bytearray((folder / 'ssshow.template').read_bytes())
source_offset, target_offset, length = 887501, 791744, 395
if image[target_offset:target_offset + length] != bytes(length):
    raise ValueError('Unexpected template resource')
image[target_offset:target_offset + length] = base[source_offset:source_offset + length]
expected = (folder / 'update.txt').read_text(encoding='ascii').splitlines()[2]
if hashlib.sha256(image).hexdigest() != expected:
    raise ValueError('Assembled image does not match the signed release.')
(folder / 'ssshow.exe').write_bytes(image)
