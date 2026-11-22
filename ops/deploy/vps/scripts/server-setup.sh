#!/usr/bin/env bash
# One-time setup of a fresh Ubuntu 24.04 server (Hetzner Cloud, DigitalOcean droplet or any VPS) for LlanSys.
# Run as root:  bash server-setup.sh "<your SSH public key>" "<GitHub Actions deploy public key>"
#
# What it does: security updates on autopilot, firewall (SSH + HTTP/HTTPS only), SSH keys only (no passwords,
# no root login), fail2ban, Docker from Docker's official apt repository, a "deploy" user for GitHub Actions,
# the /opt/llansys folder layout and a nightly backup job. Safe to re-run.
set -euo pipefail

ADMIN_KEY="${1:?Pass your SSH public key as the first argument}"
DEPLOY_KEY="${2:?Pass the GitHub Actions deploy public key as the second argument}"

if [[ $EUID -ne 0 ]]; then
  echo "Run as root." >&2
  exit 1
fi

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get -y upgrade
apt-get install -y ca-certificates curl gnupg ufw fail2ban unattended-upgrades rclone age jq

# ---- Automatic security updates (reboots at 03:30 when a kernel update needs it) ----
cat > /etc/apt/apt.conf.d/52llansys-unattended <<'CONF'
Unattended-Upgrade::Automatic-Reboot "true";
Unattended-Upgrade::Automatic-Reboot-Time "03:30";
CONF
systemctl enable --now unattended-upgrades

# ---- Firewall: only SSH and web traffic ----
ufw default deny incoming
ufw default allow outgoing
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw allow 443/udp
ufw --force enable

# ---- Users and SSH: key-only, no root login ----
id -u llansys >/dev/null 2>&1 || adduser --disabled-password --gecos "LlanSys admin" llansys
usermod -aG sudo llansys
echo "llansys ALL=(ALL) NOPASSWD:ALL" > /etc/sudoers.d/90-llansys
id -u deploy >/dev/null 2>&1 || adduser --disabled-password --gecos "GitHub Actions deploy" deploy
for user in llansys deploy; do
  install -d -m 700 -o "$user" -g "$user" "/home/$user/.ssh"
done
echo "$ADMIN_KEY" > /home/llansys/.ssh/authorized_keys
echo "$DEPLOY_KEY" > /home/deploy/.ssh/authorized_keys
chown llansys:llansys /home/llansys/.ssh/authorized_keys
chown deploy:deploy /home/deploy/.ssh/authorized_keys
chmod 600 /home/*/.ssh/authorized_keys

cat > /etc/ssh/sshd_config.d/50-llansys.conf <<'CONF'
PermitRootLogin no
PasswordAuthentication no
KbdInteractiveAuthentication no
PubkeyAuthentication yes
MaxAuthTries 3
CONF
systemctl restart ssh

systemctl enable --now fail2ban

# ---- Docker (official apt repository) ----
if ! command -v docker >/dev/null 2>&1; then
  install -m 0755 -d /etc/apt/keyrings
  curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  chmod a+r /etc/apt/keyrings/docker.asc
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" \
    > /etc/apt/sources.list.d/docker.list
  apt-get update
  apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
fi
usermod -aG docker deploy
usermod -aG docker llansys

# ---- Folder layout (deploy owns it; secrets files are created by you, mode 600) ----
install -d -m 750 -o deploy -g deploy /opt/llansys /opt/llansys/edge /opt/llansys/app /opt/llansys/app/backups

# ---- Nightly encrypted backups at 02:15 for production (scripts are copied in by the first deploy) ----
cat > /etc/cron.d/llansys-backup <<'CRON'
15 2 * * * deploy /opt/llansys/app/scripts/backup.sh production >> /var/log/llansys-backup.log 2>&1
CRON
touch /var/log/llansys-backup.log && chown deploy:deploy /var/log/llansys-backup.log

echo
echo "Server ready. Next: create /opt/llansys/edge/.env, /opt/llansys/app/production.env and backup.env"
echo "(see ops/deploy/README.md), then run the Deploy workflow from GitHub."
