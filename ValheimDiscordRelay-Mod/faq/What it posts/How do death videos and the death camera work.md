How do death videos and the death camera work?

When the local player dies, the game records the configured time before and after the death and uploads it as an animated WebP straight from the client, together with the death message.

- Frames are kept in memory (the last ~4 seconds); disk is only used briefly while a video is encoded.
- The quality is lowered automatically until the file fits Discord's size limit. If no video can be made, only the message is sent.
- Encoding runs in the background at low priority and uses at most a quarter of your CPU cores. Failed uploads are retried with the same file.
- **Death camera:** with `Client - Death Camera` on, the camera rises and looks down at your body, and with `Look At Killer` also turns towards whatever killed you. It moves your own view as well as the video.
