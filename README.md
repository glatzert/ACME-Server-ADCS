# ACME-ADCS-Server

This project enables you to use an ACME (RFC 8555) compliant client, to request certificates via Microsoft® Windows® Server Active Directory Certificate Services.  
The ACME (RFC 8555) protocol is famously used by Let's Encrypt® and thus there's a number of clients that can be used to obtain certificates.  
If you are into PowerShell, you can e.g. use my open source module [ACME-PS](https://www.powershellgallery.com/packages/ACME-PS/).

The server currently supports server certificate issuances and is able to handle http-01, dns-01 as well as tls-alpn-01 challenges.
For issuing client certificates it supports device-attest-01 challenges, which is currently in draft state and thus 'experimental'.
It needs an Microsoft ADCS for certificate issuance, that allows auto-enrollment for the template used with the server.

[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/glatzert/ACME-Server-ADCS/badge)](https://scorecard.dev/viewer/?uri=github.com/glatzert/ACME-Server-ADCS)

## License

Please be advised that this project is _NOT_ free for commercial-use, but you may test it in any company and use it for your personal projects as you see fit, please refer to the [LICENSE](LICENSE.md) file for details.
To obain a license for commercial-use, please [contact me via e-mail](mailto:thomas@th11s.de).  
Buying the license does not include maintenance, nevertheless I also provide maintenance contracts. If you need one or you need help in getting the service up and running, please use the e-mail-address above.  

The software is provided "as is", without warranty of any kind.

## Implemented features

- ACME [(RFC 8555)](https://www.rfc-editor.org/rfc/rfc8555) compliant server for certificate issuance
- Certificate issuance via Microsoft® Windows® Server Active Directory Certificate Services
- Challenge types: 
    - `http-01`
    - `dns-01`
	- `tls-alpn-01`([RFC 8737](https://datatracker.ietf.org/doc/rfc8737/))
    - `dns-persist-01` (experimental, [Draft](https://datatracker.ietf.org/doc/draft-ietf-acme-dns-persist-01) until standardized)
    - `device-attest-01` (experimental, until standardized, Apple only currently) 
- ExternalAccountBinding (EAB) support ([more Information](https://glatzert.github.io/ACME-Server-ADCS/docs/eab.html))
- Identifier types: 
    - `dns` ([RFC 8555](https://www.rfc-editor.org/rfc/rfc8555#section-9.7.7))
    - `ip` ([RFC 8738](https://www.rfc-editor.org/rfc/rfc8738))
    - `permanent-identifier` (experimental, [Draft](https://www.ietf.org/archive/id/draft-acme-device-attest-03.html))
    - `hardware-module` (experimental, [Draft](https://www.ietf.org/archive/id/draft-acme-device-attest-03.html))
- [Profiles](https://glatzert.github.io/ACME-Server-ADCS/docs/topics-profiles.html) 'automatic' and ['client selected'](https://datatracker.ietf.org/doc/draft-aaron-acme-profiles/01/), which allow to define different settings for different identifiers, e.g. different templates or CA servers.
- CAA validation as well as method binding ([RFC 8657](https://datatracker.ietf.org/doc/rfc8657/))

# Quickstart Guide for ACME-ADCS

[These pages](https://glatzert.github.io/ACME-Server-ADCS/) will help you to get started with ACME-ADCS to issue certificates via Microsoft® Windows® Server Active Directory Certificate Services (ADCS) using the ACME protocol.  
[V3.0 Docs](https://glatzert.github.io/ACME-Server-ADCS/docs-v3.0/prereqs.html)

For instructions on how to get ACME-ADCS 2.1 up and running, please refer to the [Readme of that Version](https://github.com/glatzert/ACME-Server-ADCS/tree/releases/2.1.0).

# Acknowledgements

This project uses software licensed under the MIT or Apache 2.0 license:
- [DnsClient.Net](https://github.com/MichaCo/DnsClient.NET) (MIT)
- [Karambolo.Extensions.Logging.File.Json](https://github.com/adams85/filelogger) (MIT)
- [Microsoft.IdentitiyModel.Tokens](https://github.com/AzureAD/azure-activedirectory-identitymodel-extensions-for-dotnet) (MIT)
- [Microsoft AspNetCore](https://github.com/dotnet/aspnetcore) and other Microsoft.* or System.* libraries (MIT)
- [CycloneDX](https://github.com/CycloneDX/cyclonedx-dotnet/) (Apache 2.0)
