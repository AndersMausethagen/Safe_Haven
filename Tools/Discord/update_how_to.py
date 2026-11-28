"""
Puts the current #how-to-playtest text (setup_server.HOW_TO) in the channel: edits the bot's own post there, or posts it, and pins it.
Run after changing HOW_TO: `python Tools/Discord/update_how_to.py` (reads the bot token and the server from
AgentScripts/discord.local.json, as setup_server.py does). `--dry-run` prints what it would do.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import setup_server as server  # noqa: E402


def main():
    dry = "--dry-run" in sys.argv
    config = server.load_config()
    if not config.get("token") or not config.get("guild"):
        raise SystemExit("Put the bot token and the server id in AgentScripts/discord.local.json first.")

    api = server.Discord(config["token"])
    me = api.call("GET", "/users/@me")
    channels = api.call("GET", f"/guilds/{config['guild']}/channels")
    channel = next((c for c in channels if c["name"] == "how-to-playtest"), None)
    if channel is None:
        raise SystemExit("No #how-to-playtest channel: run setup_server.py first.")

    messages = api.call("GET", f"/channels/{channel['id']}/messages?limit=50") or []
    own = [m for m in messages if m["author"]["id"] == me["id"]]
    if dry:
        print(f"would {'edit' if own else 'post'} in #how-to-playtest ({len(server.HOW_TO)} characters) and pin it")
        return

    if own:
        message = api.call("PATCH", f"/channels/{channel['id']}/messages/{own[-1]['id']}", {"content": server.HOW_TO})
        print("edited the post in #how-to-playtest")
    else:
        message = api.call("POST", f"/channels/{channel['id']}/messages", {"content": server.HOW_TO})
        print("posted in #how-to-playtest")

    api.call("PUT", f"/channels/{channel['id']}/pins/{message['id']}")
    print("pinned")


if __name__ == "__main__":
    main()
