# Installing Athenaeum

First the **server**, on the computer that has your books and stays on. Then the **apps**, on everything else.
All the files are in the [latest release](../../../releases/latest).

| The server on | The apps on |
|---|---|
| [Windows](#windows) | [Android](#android) |
| [Windows, with the .msi](#windows-with-the-msi) | [Windows](#windows-app) |
| [Debian and Ubuntu](#debian-and-ubuntu) | [Linux](#linux-app) |
| [Other Linux](#other-linux) | [iPhone, iPad, Mac, TV](#iphone-ipad-mac-tv) |
| [Docker](#docker) | |

Then: [the first start](#the-first-start), [updating](#updating), [uninstalling](#uninstalling),
[when something does not work](#when-something-does-not-work).

---

# The server

**What it needs**: a 64-bit computer (Intel or AMD), with Windows 10, 11 or Server 2016 and later, or a Linux with systemd.
Nothing else to install. On a NAS, a Raspberry Pi (64-bit) or anything else that runs containers, use [Docker](#docker).

## Windows

1. Download `AthenaeumServer-…-win-x64-setup.exe` and run it.
2. Windows says that it protected your computer, because the installer is not signed yet. Click **More info**, then **Run
   anyway**.
3. **Program folder**: keep the one that is offered.
4. **Server settings**:
   - *Data folder*: where the library, the covers and the accounts will live. A fast local disk is best. Your books stay where
     they are.
   - *HTTP port*: `8100`, unless something else uses it. The installer tells you.
   - *Base URL*: leave it empty.
   - Leave the three boxes ticked: Windows service, firewall, Start menu.
5. **Open Athenaeum in the browser**, on the last page, takes you to [the first start](#the-first-start).

The server now starts with Windows, even when nobody is signed in.

**The owl next to the clock** (click the `^` arrow if you do not see it):

- double-click it to open Athenaeum;
- right-click it to **start, stop or restart** the server, or to open its data and its logs. Windows may ask for an
  administrator;
- it is grey with a red dot when the server is stopped, and tells you when that happens;
- *Hide this icon* closes the owl only, never the server. It comes back from the Start menu.

## Windows, with the .msi

For administrators: group policy, Intune, scripts. The letters at the end (`-en`, `-fr`, `-es`, `-it`, `-pt`, `-de`, `-ru`, `-ja`,
`-ar`) only change the language of the installer.

```
msiexec /i AthenaeumServer-4.2.0-win-x64-en.msi /qn DATADIR=D:\Athenaeum PORT=8100
```

The `.exe` can be quiet too: `AthenaeumServer-4.2.0-win-x64-setup.exe /S /DATADIR=D:\Athenaeum /PORT=8100`.

## Debian and Ubuntu

```sh
sudo apt install ./athenaeum-server_4.2.0_amd64.deb
```

The `./` matters: it tells apt that this is a file. The server starts by itself, on port 8100. To change the port or the data
folder:

```sh
sudo athenaeum setup --port 8200 --data-dir /srv/athenaeum
sudo systemctl restart athenaeum
```

**Let it read your books.** The server runs as the user `athenaeum`. If your folders are private, give it the right to read
them, for example with `sudo setfacl -R -m u:athenaeum:rX /srv/media`.

## Other Linux

One file for Fedora, openSUSE, Arch and all the others that have systemd:

```sh
sudo bash athenaeum-server-4.2.0-linux-x64.run
```

It asks for the data folder and the port, makes the service, and opens the firewall. Without questions: `--yes`. Everything
else: `--help`.

## Docker

1. Put [`compose.yaml`](../compose.yaml) in a new folder, and change the lines marked `<--`: the user your files belong to, your
   time zone, and your folders.
2. In that folder:

   ```sh
   docker compose up -d
   ```
3. Open `http://localhost:8100`, or the address of that machine, for [the first start](#the-first-start). When you add a library,
   your folders are under `/media`.

| | |
|---|---|
| `/data` | Settings, accounts, covers, plugins. **This is what you back up.** Keep it on a local disk, not on a network share. |
| `/media/…` | Your books, one line per folder. Athenaeum never changes them. With `:ro` (read-only) everything works, but [information and pictures are not kept next to the books](folders.md#what-athenaeum-writes-there), and nothing can be deleted from the pages. The folder of podcasts that you subscribe to must be writable. |
| `PUID`, `PGID` | The user and group the server runs as, `1000` if you say nothing. They must be allowed to read your books. `id` shows yours. |
| `TZ` | Your time zone, such as `Europe/Paris`. |
| Port | `8100` in the container. For another one outside: `"8200:8100"`. |

- **Updating**: `docker compose pull`, then `docker compose up -d`.
- **Stopping**: `docker compose down`. Your data stays in its folder.
- **A version of your choice**: replace `latest` by its number, such as `:4.2.0`.
- **Building it yourself**: `docker build -t athenaeum .` in a copy of this repository.
- Leave the data folder on `/data` in the dashboard: to move it, change the left side of the `volumes` line instead.

## The first start

Open **http://localhost:8100** on the server, or `http://` followed by the server's address and `:8100` from another computer.

1. Choose the language.
2. Make your account. It is the administrator's.
3. Add your libraries: a type, a name, and the folders where your files are.
4. Choose the language of the summaries. Athenaeum starts to sort and to look for covers. You can use it while it works.

Next: [how to use it](../README.md#how-to-use-it), and [open it from outside your home](server.md#behind-a-reverse-proxy).

## Updating

The dashboard says when a newer version is out, with what is new and the right file. It asks GitHub twice a day at most; turn
that off in **Administration › Settings**.

Run the newer file, the same way. It finds the server, asks if you want to update it, and keeps your libraries, accounts,
settings and plugins.

```sh
sudo apt install ./athenaeum-server_…_amd64.deb          # Debian, Ubuntu
sudo bash athenaeum-server-…-linux-x64.run --update      # other Linux
```

Plugins are updated in **Administration › Plugins**.

## Uninstalling

| | |
|---|---|
| Windows | *Settings › Apps › Athenaeum Server › Uninstall*. It asks if the data should go too. |
| Debian, Ubuntu | `sudo apt remove athenaeum-server`, or `apt purge` to delete the data as well |
| Other Linux | `sudo bash athenaeum-server-….run --uninstall`, with `--purge` to delete the data as well |

Your books are never touched.

---

# The apps

They show your own server: install the server first. At the first start, the app looks for it on your network. Click it, or
type its address, the same as in your browser. Then pick your name, as on the web.

<img src="images/app-connect.webp" width="720" alt="The first page of the apps, which found a server">

At home, the address looks like `192.168.0.10:8100`. From outside, it is the one you gave your server, such as
`books.example.com`.

## Android

Android 8 or later.

1. On the phone, open the [latest release](../../../releases/latest) and download `Athenaeum-…-android.apk`.
2. Open the file. Android asks if your browser may install apps: **Settings**, allow it, and come back.
3. **Install**, then **Open**. If Play Protect asks, choose to install anyway: the app does not come from the Play Store.
4. The first time that you listen, allow **notifications**. They are the player on your lock screen.

It keeps playing with the screen off, answers to the buttons of your headset, and shows comics in true full screen. To update,
install the newer file over it.

**Without a connection.** On the page of a book, tap **Keep on this device**; on a series, choose how many. When the server is
out of reach, the app opens on the books that are on the phone. Your places are sent when the server is back. *On this
device*, in the menu, shows what is there and how much room it takes, and can wait for Wi-Fi to download.

**On the home screen.** Two widgets: what you are in the middle of, and a shelf of covers. Keep a finger on the home screen, *Widgets*, *Athenaeum*.

**In the car.** Android Auto shows your audiobooks and podcasts, what you began first, with their chapters, and answers to *play The Time Machine on Athenaeum*. Because the app does not come from the Play Store, allow it once: in the
settings of Android Auto, press *Version* several times to open the developer settings, and turn on *Unknown sources*.

*To change server*: on the sign-in page, **Change server**.

## Windows app

1. Download `Athenaeum-…-windows-setup.exe` and run it. As for the server: **More info**, then **Run anyway**.
2. It installs for you only, no administrator needed.

`Athenaeum-…-windows-portable.zip` needs no install: unzip it anywhere, and run `athenaeum.exe`.

Close the window while a book plays: it goes on, next to the clock. The media keys of your keyboard work. `F11` is full screen.

The app uses Microsoft Edge WebView2, which is part of Windows 11 and of nearly every Windows 10. The installer gets it when it
is missing.

## Linux app

| | |
|---|---|
| Debian 13, Ubuntu 24.04 and later | `sudo apt install ./Athenaeum_…_amd64.deb` |
| Fedora | `sudo dnf install ./Athenaeum-….x86_64.rpm` |
| Others | the `.AppImage`: `chmod +x`, then run it |

No sound in M4B audiobooks? Install the codecs of your distribution: `gstreamer1.0-libav` on Debian and Ubuntu.

## iPhone, iPad, Mac, TV

There is no app for them yet. Open the address of your server in the browser. On an iPhone or an iPad, *Share › Add to Home
Screen* gives it an icon and the whole screen.

**When the server is on https**, the site is an app of its own on every device: *Install* in the menu of Chrome or Edge, *Add to Dock* in Safari. **Keep on this device**, on the page of a book, then keeps it for a day without a
connection, as in the Android app. A browser that lacks room may erase what a site keeps: the Android app does not.

---

# When something does not work

| | |
|---|---|
| The page does not open on the server itself | Windows: `C:\ProgramData\Athenaeum Server\startup-error.txt` and `setup.log` say why. Linux: `sudo journalctl -u athenaeum -n 50`. |
| It opens on the server, not from another device | The firewall. Allow port 8100 for your local network. Both devices must be on the same network. |
| The port is taken | Run the installer again and choose another one, such as 8200. |
| An app does not find the server by itself | Type its address. Some networks and VPNs hide devices from each other. |
| A library stays empty | The server cannot read the folder. A drive letter of a network share, such as `Z:`, belongs to your own session: use its full address, `\\nas\books`, instead. |
| An M4B has no chapters | Scan the library again with **Full scan**, from the dashboard. If there are still none, the file has no markers inside. |

Still stuck? [Open an issue](../../../issues), with your version and what the log says.
