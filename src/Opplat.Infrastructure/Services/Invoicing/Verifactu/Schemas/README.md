# AEAT VERI*FACTU schemas

`SuministroLR.xsd`, `SuministroInformacion.xsd` and `RespuestaSuministro.xsd` are unmodified copies of the schemas the Spanish tax agency (Agencia Estatal de Administración Tributaria) publishes for implementers, downloaded from:

```
https://prewww2.aeat.es/static_files/common/internet/dep/aplicaciones/es/aeat/tikeV1.0/cont/ws/
```

The service description (`SistemaFacturacion.wsdl`) is published in the same folder.

They are embedded in `Opplat.Infrastructure` so every record is validated before it is sent. When AEAT publishes a new version, replace the files and run the `Verifactu` tests.

`xmldsig-stub.xsd` is ours; it replaces the W3C signature schema, which VERI*FACTU submissions do not use.
