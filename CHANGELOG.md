# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Added OpenAI-compatible HTTP telemetry handler with OpenTelemetry traces and metrics, content redaction, streaming support, and one-line DI registration.
- Token usage is read under both OpenAI names (`prompt_tokens` and `input_tokens`), and only the reported counts are recorded.
- Initial project structure from the factory utility template.
