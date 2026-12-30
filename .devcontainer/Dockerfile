# FamilyHome DevContainer: .NET 10, Android workload, JDK 21, Android SDK

# Scanners of the Security Gate (scripts/security-gate.sh): the same images and versions as .github/workflows/security-lint.yml
# (.github/workflows/devcontainer.yml checks that they match). The container has no Docker, so the binaries are copied.
FROM zricethezav/gitleaks:v8.30.1@sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f AS gitleaks
FROM hadolint/hadolint:v2.19.0@sha256:bc75d960fda2b159d4cb351f4c0858bc96b0084ec2620de1dd64a8311f2aa202 AS hadolint
FROM rhysd/actionlint:1.7.12@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667 AS actionlint
FROM koalaman/shellcheck:v0.12.0@sha256:58f379f5dc85dd049c9795f66706745f7cf9c8638f5149f4a5b87c0d42de4149 AS shellcheck

FROM mcr.microsoft.com/devcontainers/base:2.0-ubuntu-24.04@sha256:d94c97dd9cacf183d0a6fd12a8e87b526e9e928307674ae9c94139139c0c6eae

# Must match global.json (Android lock file, docs/SECURITY-CONCEPT.md 6.3); checked in devcontainer.yml
ARG DOTNET_SDK_VERSION=10.0.405
ARG ANDROID_CMDLINE_TOOLS=16111833
ARG ANDROID_PLATFORM=android-36
ARG ANDROID_BUILD_TOOLS=36.0.0

ENV DOTNET_ROOT=/usr/share/dotnet \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    # No telemetry (AGENTS.md): OpenSpec sends usage statistics unless switched off; DO_NOT_TRACK covers other tools
    OPENSPEC_TELEMETRY=0 \
    DO_NOT_TRACK=1 \
    # Semgrep: no metrics and no version check (it would contact semgrep.dev on every call, --version included)
    SEMGREP_SEND_METRICS=off \
    SEMGREP_ENABLE_VERSION_CHECK=0 \
    # Ubuntu's OpenJDK 21 follows the Ubuntu security updates on a rebuild and needs no further package source; CI and
    # release builds use Microsoft's build, which the .NET for Android docs recommend. amd64 only: the Android SDK
    # build tools exist only for x86_64 Linux. devcontainer.yml checks that JAVA_HOME is a JDK 21.
    JAVA_HOME=/usr/lib/jvm/java-21-openjdk-amd64 \
    ANDROID_HOME=/opt/android-sdk \
    ANDROID_SDK_ROOT=/opt/android-sdk
ENV PATH=${PATH}:${DOTNET_ROOT}:/home/vscode/.dotnet/tools:${ANDROID_HOME}/cmdline-tools/latest/bin:${ANDROID_HOME}/platform-tools

SHELL ["/bin/bash", "-o", "pipefail", "-c"]

# Dev image: packages deliberately not pinned (they follow the Ubuntu security updates on a rebuild)
# hadolint ignore=DL3008
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        openjdk-21-jdk-headless unzip curl ca-certificates libicu74 \
        postgresql-client sqlite3 pipx \
        iptables ipset dnsutils aggregate jq \
        # Screenshots and input in the noVNC desktop (DISPLAY=:1), e.g. `import -window root shot.png`, `xdotool click 1`
        xdotool imagemagick \
    && rm -rf /var/lib/apt/lists/*

# .NET SDK
RUN curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --version ${DOTNET_SDK_VERSION} --install-dir ${DOTNET_ROOT} \
    && ln -sf ${DOTNET_ROOT}/dotnet /usr/local/bin/dotnet \
    && rm /tmp/dotnet-install.sh \
    && dotnet workload install android \
    && dotnet --info

# Android SDK (Command-line tools, Platform, Build-Tools, Platform-Tools/adb)
RUN mkdir -p ${ANDROID_HOME}/cmdline-tools \
    && curl -fsSL https://dl.google.com/android/repository/commandlinetools-linux-${ANDROID_CMDLINE_TOOLS}_latest.zip -o /tmp/clt.zip \
    && unzip -q /tmp/clt.zip -d ${ANDROID_HOME}/cmdline-tools \
    && mv ${ANDROID_HOME}/cmdline-tools/cmdline-tools ${ANDROID_HOME}/cmdline-tools/latest \
    && rm /tmp/clt.zip \
    # "yes" ends with SIGPIPE once sdkmanager is done; with pipefail that would be exit 141
    && (yes || true) | sdkmanager --licenses > /dev/null \
    && sdkmanager "platform-tools" "platforms;${ANDROID_PLATFORM}" "build-tools;${ANDROID_BUILD_TOOLS}" \
    && chown -R vscode:vscode ${ANDROID_HOME}

# Security Gate scanners, root-owned so that code in the container cannot change them
ARG SEMGREP_VERSION=1.190.0
ARG ZIZMOR_VERSION=1.34.0
COPY --from=gitleaks --chmod=0755 /usr/bin/gitleaks /usr/local/bin/gitleaks
COPY --from=hadolint --chmod=0755 /bin/hadolint /usr/local/bin/hadolint
COPY --from=actionlint --chmod=0755 /usr/local/bin/actionlint /usr/local/bin/actionlint
COPY --from=shellcheck --chmod=0755 /bin/shellcheck /usr/local/bin/shellcheck
RUN export PIPX_HOME=/opt/pipx PIPX_BIN_DIR=/usr/local/bin \
    && pipx install "semgrep==${SEMGREP_VERSION}" \
    && pipx install "zizmor==${ZIZMOR_VERSION}"

# Egress firewall (openspec/specs/dev-environment/spec.md), started as root by docker-compose.yml; not writable for the
# user.
# Own name on purpose: the claude-code feature installs Anthropic's reference script as /usr/local/bin/init-firewall.sh
# after this Dockerfile and would overwrite ours (its `iptables -t nat -F` also breaks Docker's DNS).
COPY --chmod=0755 init-firewall.sh /usr/local/bin/familyhome-firewall.sh

# No sudo for the user: the firewall must not be switchable off from inside. Tools come only through this file.
# Directories for the named volumes belong to the user, so that new volumes do too (no chown at runtime).
RUN rm -f /etc/sudoers.d/vscode \
    && install -d -o vscode -g vscode /home/vscode/.nuget /home/vscode/.claude \
    && install -d -m 700 -o vscode -g vscode /home/vscode/.signing \
    && install -d -o vscode -g vscode /home/vscode/.config \
    && install -d -m 700 -o vscode -g vscode /home/vscode/.config/gh \
    && install -d -o vscode -g vscode /home/vscode/.aspnet \
    && install -d -m 700 -o vscode -g vscode /home/vscode/.aspnet/DataProtection-Keys

USER vscode
RUN dotnet tool install --global dotnet-ef
