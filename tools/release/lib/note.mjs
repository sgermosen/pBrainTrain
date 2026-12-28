// The note that stays with the key, for the owner of the app.
export const note = ({ id, store, sha256, until, today }) => `LA LLAVE QUE FIRMA LA APP DE ANDROID
${id}, creada el ${today}

QUÉ HAY AQUÍ

  ${store}
      La llave, con su certificado. Con ella se firma todo: el APK que se manda a mano y el
      paquete (.aab) que se sube a Google Play. Sirve hasta ${until}.

  .env
      Lo que hace falta para abrirla:
        ANDROID_KEYSTORE            el archivo de arriba
        ANDROID_KEY_ALIAS           el nombre de la llave dentro de ese archivo
        ANDROID_KEYSTORE_PASSWORD   su contraseña. No está escrita en ninguna otra parte
        ANDROID_KEY_SHA256          la huella de su certificado. No es secreta

  LEEME.txt
      Esta nota.

SI SE PIERDE, LA APP NO SE PUEDE ACTUALIZAR NUNCA MÁS

  Android solo cambia una app por otra más nueva si las dos llevan la misma firma. Sin el
  archivo .p12, o sin su contraseña, nadie puede volver a firmar: quien ya tiene la app se
  queda para siempre con la que tiene, o la borra y pierde su progreso. Una llave nueva no
  lo arregla, y nadie la puede recuperar.

  Por eso esta carpeta se respalda entera, hoy, en dos sitios fuera de esta computadora.

QUIÉN LA PUEDE TENER

  Quien tenga estos archivos puede hacer una app falsa que el teléfono tome por la tuya. No
  se mandan por correo ni por chat, y no se guardan en ningún repositorio de git. A Google
  Play se le entrega una copia cifrada, y solo con tools/release/play-key.mjs.

CÓMO SABER QUE ES ELLA

  La huella SHA-256 de su certificado es:

  ${sha256}

  Google Play enseña, en su página de la firma de apps, la huella de la llave con la que
  firma la tuya. Tiene que ser esta misma. Si es otra, no publiques.
`;
