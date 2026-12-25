import { useEffect, useRef, useState } from "react";
import { NINGUNO } from "../lib/cabeceraVenta";
import { api } from "../lib/cliente";
import { fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { leerBase64, type EntornoAeat, type SituacionVerifactu } from "../lib/verifactu";
import { Confirmacion } from "./BajaTercero";
import { DatosDocumento } from "./DocumentoLeido";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

const MODALIDADES: Record<string, string> = { NoVerifactu: "Sin remisión a la AEAT", Verifactu: "VERI*FACTU", Sii: "Acogida al SII" };

/** El certificado, el entorno, quién presenta y a quién se avisa. Activar la remisión es elegir la modalidad VERI*FACTU. */
export function ConfiguracionVerifactu({ situacion: s, onCambio }: { situacion: SituacionVerifactu; onCambio: (s: SituacionVerifactu) => void }) {
  const toast = useToast();
  const puede = sesion.tienePermiso("empresa.ajustes");
  const [form, setForm] = useState(() => aForm(s));
  const [usuarios, setUsuarios] = useState<{ usuarioId: string; nombre: string }[]>([]);
  const [dialogo, setDialogo] = useState<"certificado" | "quitar" | "produccion" | "activar" | "desactivar" | "fin" | null>(null);
  const [guardando, setGuardando] = useState(false);
  useEffect(() => setForm(aForm(s)), [s]);
  useEffect(() => {
    if (puede) api.get<{ usuarioId: string; nombre: string; estado?: string }[]>("/usuarios").then((l) => setUsuarios((Array.isArray(l) ? l : []).filter((u) => !u.estado || u.estado === "Activa"))).catch(() => undefined);
  }, [puede]);

  const c = s.certificado;
  const activa = s.modalidad === "Verifactu";
  const terminada = !!s.finRemision && s.finRemision < hoyIso();
  const cambia = JSON.stringify(form) !== JSON.stringify(aForm(s));
  async function guardar(finRemision = !!s.finRemision) {
    setGuardando(true);
    try {
      onCambio(await api.put<SituacionVerifactu>("/verifactu/configuracion", {
        entorno: form.entorno, representanteNif: form.representanteNif.trim() || null, representanteNombre: form.representanteNombre.trim() || null, finRemision, responsableId: form.responsableId || NINGUNO,
      }));
      toast("Configuración guardada.", "ok");
    } finally {
      setGuardando(false);
    }
  }
  const pedirGuardar = () => (form.entorno === "Produccion" && s.entorno === "Pruebas" ? setDialogo("produccion") : void guardar().catch((e: Error) => toast(e.message, "err")));
  async function modalidad(nueva: string) {
    await api.put("/empresas/actual/modalidad-facturacion", { modalidadFacturacion: nueva });
    onCambio(await api.get<SituacionVerifactu>("/verifactu"));
    setDialogo(null);
    toast(nueva === "Verifactu" ? "Remisión a la AEAT activada." : "Remisión a la AEAT desactivada.", "ok");
  }

  return (
    <>
      <section className="tarjeta-lista tarjeta-seccion" aria-label="Remisión">
        <div className="cabecera-tarjeta en-linea">
          <h2>Remisión a la AEAT</h2>
          {puede && <span className="acciones-cabecera">
            {activa ? (
              <>
                {s.enProduccionDesde && !s.finRemision && <button type="button" className="btn small secondary" onClick={() => setDialogo("fin")}>Finalizar remisión</button>}
                {s.finRemision && !terminada && <button type="button" className="btn small secondary" disabled={guardando} onClick={() => void guardar(false).catch((e: Error) => toast(e.message, "err"))}>Continuar remisión</button>}
                {(!s.enProduccionDesde || terminada) && <button type="button" className="btn small secondary" onClick={() => setDialogo("desactivar")}>Desactivar</button>}
              </>
            ) : s.modalidad !== "Sii" && <button type="button" className="btn small" disabled={!c || c.caducado} onClick={() => setDialogo("activar")}>Activar VERI*FACTU</button>}
          </span>}
        </div>
        <div className="cuerpo-tarjeta">
          <DatosDocumento datos={[["Modalidad de facturación", MODALIDADES[s.modalidad] ?? s.modalidad], ["Remisión con efectos desde", s.enProduccionDesde && fecha(s.enProduccionDesde)], ["Fin de la remisión", s.finRemision && fecha(s.finRemision)]]} />
        </div>
      </section>

      <section className="tarjeta-lista tarjeta-seccion" aria-label="Certificado electrónico">
        <div className="cabecera-tarjeta en-linea">
          <h2>Certificado electrónico</h2>
          {puede && <span className="acciones-cabecera">
            {c && !activa && <button type="button" className="btn small terciario" onClick={() => setDialogo("quitar")}>Quitar</button>}
            <button type="button" className={c ? "btn small secondary" : "btn small"} onClick={() => setDialogo("certificado")}>{c ? "Sustituir" : "Cargar certificado"}</button>
          </span>}
        </div>
        {!c ? <p className="vacio-ficha">Sin certificado.</p> : (
          <div className="cuerpo-tarjeta">
            {(c.caducado || c.porCaducar) && <p className={c.caducado ? "aviso error" : "aviso"} role="alert">{c.caducado ? "Caducó" : "Caduca"} el {fecha(c.hasta)}.</p>}
            {c.deOtro && !s.representanteNif && <p className="aviso" role="note">El certificado no es de la empresa: su titular debe ser representante o colaborador social ante la AEAT.</p>}
            <DatosDocumento datos={[["Titular", c.titular], ["NIF", c.nif && <span className="mono">{c.nif}</span>], ["Emisor", c.emisor], ["Validez", `${fecha(c.desde)} – ${fecha(c.hasta)}`], ["Clase", c.deSello ? "Sello de entidad" : "Representante o persona física"], ["Cargado", fechaHora(c.cargadoEn)]]} />
          </div>
        )}
      </section>

      <section className="tarjeta-lista tarjeta-seccion" aria-label="Presentación">
        <div className="cabecera-tarjeta en-linea"><h2>Presentación</h2>{puede && <span className="acciones-cabecera"><button type="button" className="btn small" disabled={!cambia || guardando} onClick={pedirGuardar}>Guardar</button></span>}</div>
        <div className="cuerpo-tarjeta">
          <div className="rejilla">
            <Campo etiqueta="Entorno" id="cv_entorno" ancho={2}>
              <select id="cv_entorno" disabled={!puede || !!s.enProduccionDesde} value={form.entorno} onChange={(e) => setForm({ ...form, entorno: e.target.value as EntornoAeat })}>
                <option value="Pruebas">Pruebas (sin efectos)</option><option value="Produccion">Producción</option>
              </select>
            </Campo>
            <Campo etiqueta="Responsable" id="cv_responsable" ancho={4}>
              <select id="cv_responsable" disabled={!puede} value={form.responsableId} onChange={(e) => setForm({ ...form, responsableId: e.target.value })}>
                <option value="">Ninguno</option>
                {form.responsableId && !usuarios.some((u) => u.usuarioId === form.responsableId) && <option value={form.responsableId}>Otro usuario</option>}
                {usuarios.map((u) => <option key={u.usuarioId} value={u.usuarioId}>{u.nombre}</option>)}
              </select>
            </Campo>
            <Campo etiqueta="NIF del representante" id="cv_rep_nif" ancho={2}><input id="cv_rep_nif" className="mono" maxLength={20} readOnly={!puede} value={form.representanteNif} onChange={(e) => setForm({ ...form, representanteNif: e.target.value.toUpperCase() })} /></Campo>
            <Campo etiqueta="Nombre del representante" id="cv_rep_nombre" ancho={4}><input id="cv_rep_nombre" maxLength={120} readOnly={!puede} value={form.representanteNombre} onChange={(e) => setForm({ ...form, representanteNombre: e.target.value })} /></Campo>
          </div>
        </div>
      </section>

      {dialogo === "certificado" && <CargarCertificado onCerrar={() => setDialogo(null)} onHecho={(n) => { setDialogo(null); onCambio(n); toast("Certificado cargado.", "ok"); }} />}
      {dialogo === "quitar" && <Confirmacion titulo="Quitar certificado" textoAceptar="Quitar" peligro onCancelar={() => setDialogo(null)} onAceptar={async () => { onCambio(await api.del<SituacionVerifactu>("/verifactu/certificado")); setDialogo(null); }}>Se elimina el certificado de {c?.titular}.</Confirmacion>}
      {dialogo === "produccion" && (
        <Confirmacion titulo="Remitir en producción" textoAceptar="Pasar a producción" onCancelar={() => setDialogo(null)} onAceptar={async () => { await guardar(); setDialogo(null); }}>
          Los registros se remitirán a la AEAT con efectos tributarios. Una vez aceptado el primero, no se puede volver al entorno de pruebas y la remisión se mantiene, al menos, hasta el {fecha(s.finProximo)}.{s.pendientes > 0 && ` Los ${s.pendientes} registros de prueba pendientes no se remitirán.`}
        </Confirmacion>
      )}
      {dialogo === "activar" && (
        <Confirmacion titulo="Activar VERI*FACTU" textoAceptar="Activar" onCancelar={() => setDialogo(null)} onAceptar={() => modalidad("Verifactu")}>
          Desde ahora, el registro de cada factura expedida o anulada se remite a la AEAT ({s.entorno === "Produccion" ? "entorno de producción" : "entorno de pruebas, sin efectos"}) y la factura lleva la leyenda VERI*FACTU.
        </Confirmacion>
      )}
      {dialogo === "desactivar" && (
        <Confirmacion titulo="Desactivar VERI*FACTU" textoAceptar="Desactivar" onCancelar={() => setDialogo(null)} onAceptar={() => modalidad("NoVerifactu")}>
          Los registros de las facturas nuevas dejan de remitirse. Los {s.pendientes > 0 ? `${s.pendientes} ` : ""}pendientes se siguen remitiendo.
        </Confirmacion>
      )}
      {dialogo === "fin" && (
        <Confirmacion titulo="Finalizar remisión" textoAceptar="Comunicar fin" onCancelar={() => setDialogo(null)} onAceptar={async () => { await guardar(true); setDialogo(null); }}>
          Se comunica a la AEAT que la remisión termina el {fecha(s.finProximo)}. Hasta ese día los registros se siguen remitiendo.
        </Confirmacion>
      )}
    </>
  );
}

const aForm = (s: SituacionVerifactu) => ({ entorno: s.entorno, representanteNif: s.representanteNif ?? "", representanteNombre: s.representanteNombre ?? "", responsableId: s.responsableId ?? "" });

function CargarCertificado({ onCerrar, onHecho }: { onCerrar: () => void; onHecho: (s: SituacionVerifactu) => void }) {
  const fichero = useRef<HTMLInputElement>(null);
  const [clave, setClave] = useState("");
  return (
    <Modal titulo="Certificado electrónico" textoGuardar="Cargar" onCerrar={onCerrar} onGuardar={async () => {
      const elegido = fichero.current?.files?.[0];
      if (!elegido) throw new Error("Falta el fichero del certificado.");
      onHecho(await api.post<SituacionVerifactu>("/verifactu/certificado", { fichero: await leerBase64(elegido), clave }));
    }}>
      <div className="rejilla">
        <Campo etiqueta="Fichero (.pfx, .p12)" id="cc_fichero" ancho={6}><input id="cc_fichero" ref={fichero} type="file" accept=".pfx,.p12" /></Campo>
        <Campo etiqueta="Contraseña" id="cc_clave" ancho={6}><input id="cc_clave" type="password" autoComplete="off" value={clave} onChange={(e) => setClave(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
