# Security

Please do not open a public issue for a security problem. Use **Report a vulnerability** in the Security tab of this
repository: only the maintainers see it. French or English.

The latest release is the one that gets fixes.

**Running a server that can be reached from the Internet?**
- Put it behind a reverse proxy with https, and do not open port 8100 itself.
- `token-secret.txt` in the data folder signs every session. Whoever has it can sign in as an administrator: never post it,
  and keep it out of shared backups. To change it, stop the server, delete the file, start again: everyone signs in anew.
- Somebody lost a device, or knows a password? Change the password: every other device of that account has to sign in again.
- Keep your books outside the data folder: the installers close that folder to the other accounts of the machine.
- A plugin is a program: it can do what the server can. Install those of people you trust.
