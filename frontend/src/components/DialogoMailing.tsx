import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { Modal } from "./Modal";
import {
  consultaMailing,
  descargarListado,
  esDeClientes,
  listaEmails,
  nombreArchivoCorrespondencia,
  plural,
  type ClaseListado,
  type MailingTerceros,
} from "../lib/listadoTerceros";

interface Props {
  clase: ClaseListado;
  /** Filtros del listado (consulta de la API, con «?» o vacía). */
  consulta: string;
  /** Fecha del listado, para el nombre del archivo. */
  fecha: string;
  onCerrar: () => void;
}

/**
 * Mailing a los terceros del listado: solo los que aceptan comunicaciones comerciales y, en clientes, si se pide,
 * los que no lo han indicado y ya han comprado (art. 21.2 LSSI). Dice cuántos quedan fuera y por qué; los emails se
 * copian para pegarlos en copia oculta o se exportan a CSV para combinar correspondencia. No envía nada.
 */
export function DialogoMailing({ clase, consulta, fecha, onCerrar }: Props) {
  const [incluirSinIndicar, setIncluirSinIndicar] = useState(false);
  const [mailing, setMailing] = useState<MailingTerceros | null>(null);
  const [error, setError] = useState("");
  const [aviso, setAviso] = useState("");
  const [exportando, setExportando] = useState(false);
  const clientes = esDeClientes(clase);
  const ruta = consultaMailing(consulta, clientes && incluirSinIndicar);

  useEffect(() => {
    let vivo = true;
    setAviso("");
    api
      .get<MailingTerceros>(`/informes/terceros/mailing${ruta}`)
      .then((m) => {
        if (!vivo) return;
        setMailing(m ?? null);
        setError("");
      })
      .catch((e: Error) => vivo && setError(e.message || "No se pudo preparar el mailing."));
    return () => {
      vivo = false;
    };
  }, [ruta]);

  async function copiar() {
    if (!mailing) return;
    try {
      await navigator.clipboard.writeText(listaEmails(mailing));
      setAviso(`${mailing.destinatarios.length} emails copiados. Pégalos en «CCO» para que nadie vea los de los demás.`);
    } catch {
      setError("El navegador no deja copiar; usa la exportación a CSV.");
    }
  }

  async function exportar() {
    setExportando(true);
    setError("");
    try {
      await descargarListado(`/informes/terceros/mailing/csv${ruta}`, nombreArchivoCorrespondencia("mailing", clase, fecha));
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : "No se pudo exportar el mailing.");
    } finally {
      setExportando(false);
    }
  }

  const x = mailing?.excluidos;
  const motivos = x
    ? [
        { n: x.rechazan, texto: ["no acepta publicidad", "no aceptan publicidad"] },
        {
          n: x.sinConsentimiento,
          texto: clientes && mailing?.incluyeSinIndicar
            ? ["potencial sin indicar", "potenciales sin indicar"]
            : ["no lo ha indicado", "no lo han indicado"],
        },
        { n: x.sinEmail, texto: ["no tiene email", "no tienen email"] },
        { n: x.repetidos, texto: ["repite un email", "repiten un email"] },
      ]
        .filter((m) => m.n > 0)
        .map((m) => ({ n: m.n, texto: m.n === 1 ? m.texto[0] : m.texto[1] }))
    : [];
  const vacio = !mailing || mailing.destinatarios.length === 0;
  return (
    <Modal titulo="Mailing" onCerrar={onCerrar}>
      <div className="dialogo-mailing">
        {clientes && (
          <label className="casilla">
            <input type="checkbox" checked={incluirSinIndicar} onChange={(e) => setIncluirSinIndicar(e.target.checked)} />
            Incluir clientes que no lo han indicado (con compras previas, art. 21.2 LSSI)
          </label>
        )}
        {error && <p className="aviso error" role="alert">{error}</p>}
        {mailing && (
          <>
            <p className="resumen-etiquetas" aria-live="polite">
              <strong>{mailing.destinatarios.length} {mailing.destinatarios.length === 1 ? "destinatario" : "destinatarios"}</strong> de {mailing.total} {plural(clase)} del listado
            </p>
            {motivos.length > 0 && (
              <ul className="motivos-mailing" aria-label="Fuera del mailing">
                {motivos.map((m) => (
                  <li key={m.texto}><strong>{m.n}</strong> {m.texto}</li>
                ))}
              </ul>
            )}
            {mailing.destinatarios.length > 0 && (
              <div className="tabla-desplazable destinatarios-mailing">
                <table className="tabla-ficha" aria-label="Destinatarios">
                  <thead>
                    <tr>
                      <th>Nombre</th>
                      <th>Email</th>
                      <th>Contacto</th>
                    </tr>
                  </thead>
                  <tbody>
                    {mailing.destinatarios.map((d) => (
                      <tr key={d.id}>
                        <td>
                          {d.nombre}
                          {d.comunicaciones === "SinIndicar" && <span className="pill info">Sin indicar</span>}
                        </td>
                        <td>{d.email}</td>
                        <td>{d.contacto ?? "—"}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </>
        )}
        {aviso && <p className="aviso" role="status">{aviso}</p>}
        <div className="acciones-dialogo">
          <button type="button" className="btn small secondary" onClick={() => void copiar()} disabled={vacio}>Copiar emails</button>
          <button type="button" className="btn small" onClick={() => void exportar()} disabled={vacio || exportando}>
            {exportando ? "Exportando…" : "Exportar CSV"}
          </button>
        </div>
      </div>
    </Modal>
  );
}
