import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { ApiError } from "../lib/api";
import { fecha, fechaHora } from "../lib/format";
import { useIr } from "../lib/ruta";
import { dentroDeMarco } from "../lib/marco";
import { sesion } from "../lib/sesion";
import { descargarCarta, type CartaPorte } from "../lib/cartasPorte";
import { enlaceWhatsApp, EXENCIONES, guardarFichero, versionesDeca } from "../lib/deca";
import { Campo } from "./Ficha";

interface Props {
  carta: CartaPorte;
  /** Hay cambios en la ficha que la carta guardada aún no tiene. */
  sinGuardar: boolean;
  /** El del transportista. */
  email: string;
  /** El del conductor. */
  telefono: string;
  onCambio: (carta: CartaPorte) => void;
}

type Tarea = "emitir" | "correo" | "pdf" | "qr" | null;

/**
 * El documento electrónico de control (DeCA) de una carta de porte: se emite cuando está completa y, desde ahí, se le hace llegar al
 * conductor (código QR, dirección, correo o WhatsApp). Cada modificación queda con su motivo, lo que decía y su fichero.
 */
export function DecaCarta({ carta, sinGuardar, email, telefono, onCambio }: Props) {
  const navegar = useIr();
  const ir = dentroDeMarco() ? undefined : navegar;
  const { deca } = carta;
  const anulada = carta.estado === "Anulada";
  const [haciendo, setHaciendo] = useState<Tarea>(null);
  const [error, setError] = useState<{ mensaje: string; codigo?: string } | null>(null);
  const [hecho, setHecho] = useState("");
  const [para, setPara] = useState<string | null>(null);
  const [qr, setQr] = useState<{ fichero: Blob; url: string } | null>(null);
  const nombre = `DeCA-${carta.numeroCompleto.replace(/\//g, "-")}`;
  const destinatarios = para ?? email;

  useEffect(() => {
    if (!deca?.url) return;
    let url = "";
    let vigente = true;
    api.archivo(`/cartas-porte/${carta.id}/deca/qr`)
      .then((fichero) => {
        if (!vigente) return;
        url = URL.createObjectURL(fichero);
        setQr({ fichero, url });
      })
      .catch(() => undefined);
    return () => {
      vigente = false;
      if (url) URL.revokeObjectURL(url);
    };
  }, [carta.id, deca?.url]);

  async function hacer(tarea: Tarea, accion: () => Promise<string | void>) {
    setHaciendo(tarea);
    setError(null);
    setHecho("");
    try {
      setHecho((await accion()) ?? "");
    } catch (e) {
      setError({ mensaje: e instanceof Error ? e.message : "No se pudo completar.", codigo: e instanceof ApiError ? e.codigo : undefined });
    } finally {
      setHaciendo(null);
    }
  }

  const emitir = () => hacer("emitir", async () => {
    const r = await api.post<CartaPorte>(`/cartas-porte/${carta.id}/deca`);
    if (r) onCambio(r);
    return "DeCA emitido. Haz llegar al conductor el PDF o su código QR antes de que salga.";
  });
  const enviar = () => hacer("correo", async () => {
    const r = await api.post<{ enviadoA: string }>(`/cartas-porte/${carta.id}/deca/enviar`, { email: destinatarios.trim() || null });
    return `Enviado a ${r?.enviadoA ?? destinatarios}.`;
  });
  const copiar = () => hacer(null, async () => {
    await navigator.clipboard.writeText(deca?.url ?? "");
    return "Dirección copiada.";
  });

  const mensajes = (
    <>
      {error && (
        <div className="aviso error" role="alert">
          {error.mensaje}
          {error.codigo === "cartaporte.deca_sin_direccion" && ir && sesion.tienePermiso("empresa.ajustes") && (
            <button type="button" className="btn small secondary" onClick={() => ir("/parametros?ver=ajustes")}>Abrir Parámetros</button>
          )}
        </div>
      )}
      {hecho && <div className="aviso" role="status">{hecho}</div>}
    </>
  );

  if (!deca) {
    const exencion = EXENCIONES.find((x) => x.valor === carta.exencionDeca && x.valor !== "Ninguna");
    if (carta.estadoDeca !== "Pendiente") {
      return (
        <div className="aviso" role="status">
          {anulada
            ? "La carta está anulada y no llegó a tener DeCA."
            : exencion
              ? `Este transporte no necesita DeCA. ${exencion.nombre.replace(/^No: (.)/, (_, letra: string) => letra.toUpperCase())}.`
              : "El DeCA es obligatorio en los transportes desde el 5 de octubre de 2026; este es anterior y le vale la carta de porte en papel."}
        </div>
      );
    }
    const faltan = carta.datosPendientes;
    return (
      <>
        <div className="aviso" role="status">
          {faltan.length
            ? `Para emitirlo falta: ${faltan.join(", ")}.`
            : sinGuardar
              ? "Guarda antes los cambios de la carta: el DeCA sale de lo que está guardado."
              : "La carta tiene todo lo que pide el documento de control. Emítelo antes de que salga el camión; el conductor lo lleva en el móvil o impreso."}
        </div>
        {mensajes}
        <div className="acciones-deca">
          <button type="button" className="btn small" onClick={() => void emitir()} disabled={faltan.length > 0 || sinGuardar || haciendo !== null}>
            {haciendo === "emitir" ? "Emitiendo…" : "Emitir DeCA"}
          </button>
        </div>
      </>
    );
  }

  const viaje = `${carta.lugarOrigen} → ${carta.envios.length === 1 ? carta.envios[0].lugarDestino : `${carta.envios.length} entregas`}`;
  const texto = anulada
    ? `El DeCA ${carta.numeroCompleto} (${viaje}) está ANULADO: no salgas con él. ${deca.url}`
    : `DeCA ${carta.numeroCompleto}: ${viaje}${carta.fechaCarga ? `, ${fecha(carta.fechaCarga)}` : ""}. Llévalo en el viaje: si te lo piden, enseña este documento o su código QR. ${deca.url}`;
  return (
    <>
      {anulada && <div className="aviso error" role="status">Anulado: quien lea su código QR ve que ya no ampara ningún transporte.</div>}
      {mensajes}
      <div className="deca-emitido">
        <figure className="deca-qr">
          {qr && <img src={qr.url} alt={`Código QR del DeCA ${carta.numeroCompleto}`} />}
          <button type="button" className="btn small secondary" disabled={!qr} onClick={() => qr && guardarFichero(qr.fichero, `${nombre}-QR.png`)}>Descargar el QR</button>
        </figure>
        <div className="rejilla">
          <Campo etiqueta="Emitido" id="cp_deca_emitido">
            <input id="cp_deca_emitido" value={fechaHora(deca.emitidoEn)} readOnly />
          </Campo>
          <Campo etiqueta="Última modificación" id="cp_deca_modif">
            <input id="cp_deca_modif" value={deca.modificadoEn ? fechaHora(deca.modificadoEn) : "Sin cambios"} readOnly />
          </Campo>
          <Campo etiqueta="Se puede descargar hasta" id="cp_deca_hasta">
            <input id="cp_deca_hasta" value={fecha(deca.descargaHasta)} readOnly />
          </Campo>
          <Campo etiqueta="Dirección de descarga (la del código QR)" id="cp_deca_url" ancho={6}>
            <span className="campo-con-boton">
              <input id="cp_deca_url" className="mono" value={deca.url} readOnly onFocus={(e) => e.target.select()} />
              <button type="button" className="btn small secondary" onClick={() => void copiar()}>Copiar</button>
            </span>
          </Campo>
          <Campo etiqueta="Enviar por correo a" id="cp_deca_email" ancho={6}>
            <span className="campo-con-boton">
              <input id="cp_deca_email" value={destinatarios} onChange={(e) => setPara(e.target.value)} />
              <button type="button" className="btn small secondary" onClick={() => void enviar()} disabled={haciendo !== null}>{haciendo === "correo" ? "Enviando…" : "Enviar"}</button>
            </span>
          </Campo>
        </div>
      </div>
      <div className="acciones-deca">
        <button type="button" className="btn small" disabled={haciendo !== null} onClick={() => void hacer("pdf", () => descargarCarta(carta))}>Descargar el PDF</button>
        <a className="btn small secondary" href={enlaceWhatsApp(telefono, texto)} target="_blank" rel="noreferrer">
          {telefono && carta.conductorNombre ? `WhatsApp a ${carta.conductorNombre}` : "Enviar por WhatsApp"}
        </a>
      </div>

      <h3 className="seccion-ficha">Versiones</h3>
      <table className="tabla-ficha tabla-versiones">
        <thead>
          <tr><th>Versión</th><th>Cuándo</th><th>Motivo y cambios</th><th /></tr>
        </thead>
        <tbody>
          {versionesDeca(deca).map((v) => (
            <tr key={v.version}>
              <td data-titulo="Versión">{v.version}</td>
              <td data-titulo="Cuándo" className="sin-partir">{fechaHora(v.momento)}</td>
              <td data-titulo="Motivo y cambios">
                {v.motivo || "Emisión"}
                {v.cambios.map((c, i) => (
                  <div key={i} className="cambio-deca">{c.dato}: {c.antes && <s>{c.antes}</s>}{c.antes && c.ahora ? " → " : ""}{c.ahora ?? " (quitado)"}</div>
                ))}
              </td>
              <td className="acciones-fila">
                <button type="button" className="btn small ghost" aria-label={`PDF de la versión ${v.version}`} disabled={haciendo !== null}
                  onClick={() => void hacer("pdf", async () => guardarFichero(await api.archivo(`/cartas-porte/${carta.id}/deca/${v.version}`), `${nombre}-v${v.version}.pdf`))}>PDF</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
