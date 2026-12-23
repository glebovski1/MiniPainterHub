"""Stage a pinned Linux rollback from private Blob Storage before deployment."""
import argparse
from release_storage import MANIFEST, ZIP, ReleaseBlobs, add_release_arguments


def download_rollback(destination, **pin):
    blobs = ReleaseBlobs(**pin)
    with blobs.stage(destination) as staged:
        blobs.download(staged / MANIFEST)
        blobs.download(staged / ZIP)
    print(f'Verified Linux rollback from {blobs.prefix}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    add_release_arguments(parser)
    download_rollback(**vars(parser.parse_args()))
