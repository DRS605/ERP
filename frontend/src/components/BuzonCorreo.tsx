import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { Buzon, SeguridadBuzon } from "../lib/facturasRecibidas";
import { fechaHora } from "../lib/format";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

const PUERTOS: Record<SeguridadBuzon, string> = { Ssl: "993", StartTls: "143" };
const nuevo = { servidor: "", puerto: PUERTOS.Ssl, seguridad: "Ssl" as SeguridadBuzon, usuario: "", clave: "", carpeta: "INBOX", carpetaProcesados: "", intervaloMinutos: "15", activo: true, responsableId: "" };
const escrito = (b: Buzon): typeof nuevo => ({
  servidor: b.servidor, puerto: String(b.puerto), seguridad: b.seguridad, usuario: b.usuario, clave: "", carpeta: b.carpeta, carpetaProcesados: b.carpetaProcesados ?? "", intervaloMinutos: String(b.intervaloMinutos), activo: b.activo, responsableId: b.responsableId ?? "",
});

/** La cuenta de correo en la que la empresa recibe las facturas de sus proveedores. */
export function BuzonCorreo({ buzon, onGuardado, onCerrar }: { buzon: Buzon | null; onGuardado: (buzon: Buzon | null) => void; onCerrar: () => void }) {
  const toast = useToast();
  const [f, setF] = useState(() => (buzon ? escrito(buzon) : nuevo));
  const [responsables, setResponsables] = useState<{ id: string; nombre: string }[]>([]);
  const [prueba, setPrueba] = useState<{ bien: boolean; texto: string } | "probando" | null>(null);
  const [quitando, setQuitando] = useState(false);
  useEffect(() => { api.get<{ id: string; nombre: string }[]>("/recepcion/buzon/responsables").then(setResponsables).catch(() => setResponsables([])); }, []);
  const poner = (cambio: Partial<typeof f>) => { setF((x) => ({ ...x, ...cambio })); setPrueba(null); };
  const cuerpo = () => ({ ...f, puerto: Number(f.puerto) || 0, intervaloMinutos: Number(f.intervaloMinutos) || 0, clave: f.clave || null, carpetaProcesados: f.carpetaProcesados.trim() || null, responsableId: f.responsableId || null });
  async function probar() {
    setPrueba("probando");
    try {
      const { correos } = await api.post<{ correos: number }>("/recepcion/buzon/probar", cuerpo());
      setPrueba({ bien: true, texto: `Conexión correcta. ${correos === 1 ? "1 correo" : `${correos} correos`} en la carpeta.` });
    } catch (e) {
      setPrueba({ bien: false, texto: e instanceof Error ? e.message : "No se ha podido conectar." });
    }
  }
  return (
    <>
      <Modal titulo="Buzón de correo" ancho={760} onCerrar={onCerrar} onGuardar={async () => {
        onGuardado(await api.put<Buzon>("/recepcion/buzon", cuerpo()));
        toast("Buzón guardado.", "ok");
      }}>
        {buzon?.ultimoError && <p className="aviso error" role="note"><span>{buzon.ultimoError}</span></p>}
        <div className="rejilla">
          <Campo etiqueta="Servidor IMAP" id="bz_servidor" ancho={3}><input id="bz_servidor" autoFocus={!buzon} maxLength={200} autoComplete="off" value={f.servidor} onChange={(e) => poner({ servidor: e.target.value })} /></Campo>
          <Campo etiqueta="Seguridad" id="bz_seguridad">
            <select id="bz_seguridad" value={f.seguridad} onChange={(e) => {
              const seguridad = e.target.value as SeguridadBuzon;
              poner({ seguridad, ...(f.puerto === PUERTOS[f.seguridad] && { puerto: PUERTOS[seguridad] }) });
            }}><option value="Ssl">SSL/TLS</option><option value="StartTls">STARTTLS</option></select>
          </Campo>
          <Campo etiqueta="Puerto" id="bz_puerto" ancho={1}><input id="bz_puerto" className="num" type="number" min={1} max={65535} value={f.puerto} onChange={(e) => poner({ puerto: e.target.value })} /></Campo>
          <Campo etiqueta="Usuario" id="bz_usuario" ancho={3}><input id="bz_usuario" maxLength={320} autoComplete="off" value={f.usuario} onChange={(e) => poner({ usuario: e.target.value })} /></Campo>
          <Campo etiqueta={buzon?.conClave ? "Contraseña nueva" : "Contraseña"} id="bz_clave" ancho={3}><input id="bz_clave" type="password" maxLength={500} autoComplete="new-password" value={f.clave} onChange={(e) => poner({ clave: e.target.value })} /></Campo>
          <Campo etiqueta="Carpeta de entrada" id="bz_carpeta" ancho={3}><input id="bz_carpeta" maxLength={200} value={f.carpeta} onChange={(e) => poner({ carpeta: e.target.value })} /></Campo>
          <Campo etiqueta="Mover los procesados a" id="bz_procesados" ancho={3}><input id="bz_procesados" maxLength={200} value={f.carpetaProcesados} onChange={(e) => poner({ carpetaProcesados: e.target.value })} /></Campo>
          <Campo etiqueta="Revisión cada, minutos" id="bz_intervalo"><input id="bz_intervalo" className="num" type="number" min={1} max={1440} value={f.intervaloMinutos} onChange={(e) => poner({ intervaloMinutos: e.target.value })} /></Campo>
          <Campo etiqueta="Responsable" id="bz_responsable">
            <select id="bz_responsable" value={f.responsableId} onChange={(e) => poner({ responsableId: e.target.value })}>
              <option value="">Sin asignar</option>
              {responsables.map((r) => <option key={r.id} value={r.id}>{r.nombre}</option>)}
            </select>
          </Campo>
          <div className="campo casilla-campo"><label className="casilla"><input type="checkbox" checked={f.activo} onChange={(e) => poner({ activo: e.target.checked })} /> Revisión automática</label></div>
        </div>
        <p className="botones-lineas">
          <button type="button" className="btn small secondary" disabled={prueba === "probando"} onClick={() => void probar()}>{prueba === "probando" ? "Conectando…" : "Probar conexión"}</button>
          {buzon && <button type="button" className="btn small ghost peligro" onClick={() => setQuitando(true)}>Eliminar buzón</button>}
        </p>
        {buzon?.revisadoEn && <p className="dato-menor">Última revisión: {fechaHora(buzon.revisadoEn)}</p>}
        {prueba && prueba !== "probando" && <p className={prueba.bien ? "bien" : "mal"} role="status">{prueba.texto}</p>}
      </Modal>
      {quitando && (
        <Confirmacion titulo="Eliminar el buzón de correo" textoAceptar="Eliminar" peligro onCancelar={() => setQuitando(false)} onAceptar={async () => { await api.del("/recepcion/buzon"); toast("Buzón eliminado.", "ok"); onGuardado(null); }}>
          Se eliminan los datos de conexión y la contraseña. Los documentos recibidos se conservan.
        </Confirmacion>
      )}
    </>
  );
}
