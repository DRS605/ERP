import { useEffect, useState } from "react";
import { createPortal } from "react-dom";
import { api } from "../lib/cliente";
import { provinciaAlCambiarCp } from "../lib/provincias";
import type { Cliente } from "../lib/tipos";
import { Campo } from "./Ficha";
import { SelectorPais, useIdentificacion } from "./IdentidadFiscal";
import { Modal } from "./Modal";

interface Props {
  /** El cliente al que se le completan los datos. Sin él, es uno nuevo. */
  clienteId?: string;
  onHecho: (cliente: Cliente) => void;
  onCerrar: () => void;
}
const VACIO = { nifFiscal: "", nombre: "", calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES", email: "" };

/** Los datos de un cliente que hacen falta para hacerle una factura, sin dejar lo que se está haciendo: da de alta a quien no lo era o completa los de quien ya lo es. El resto está en su ficha. */
export function DatosParaFactura({ clienteId, onHecho, onCerrar }: Props) {
  const [form, setForm] = useState(VACIO);
  const [error, setError] = useState("");
  useEffect(() => {
    if (!clienteId) return;
    api.get<Cliente>(`/clientes/${clienteId}`)
      .then((c) => setForm({ nifFiscal: c.nifFiscal ?? "", nombre: c.nombre, calle: c.calle ?? "", codigoPostal: c.codigoPostal ?? "", poblacion: c.poblacion ?? "", provincia: c.provincia ?? "", pais: c.pais || "ES", email: c.email ?? "" }))
      .catch((e: Error) => setError(e.message));
  }, [clienteId]);
  const identificacion = useIdentificacion(form.nifFiscal, "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  const yaEs = identificacion?.valido ? identificacion.roles.filter((r) => r.rol === "cliente" && r.activo && r.id !== clienteId) : [];
  const conocido = identificacion?.valido && !clienteId ? identificacion.sujeto?.nombreCompleto : null;
  // De un proveedor, un transportista… ya se sabe cómo se llama.
  useEffect(() => { if (conocido) setForm((f) => (f.nombre ? f : { ...f, nombre: conocido })); }, [conocido]);
  const poner = (cambio: Partial<typeof VACIO>) => setForm((f) => ({ ...f, ...cambio }));

  async function guardar() {
    if (!form.nombre.trim()) throw new Error("Indica la razón social o el nombre y apellidos.");
    if (errorNif) throw new Error(errorNif);
    const cuerpo = Object.fromEntries(Object.entries(form).map(([k, v]) => [k, v.trim() || (k === "nifFiscal" || k === "email" ? null : "")]));
    onHecho(clienteId ? await api.put<Cliente>(`/clientes/${clienteId}`, cuerpo) : await api.post<Cliente>("/clientes", cuerpo));
  }

  // Se abre encima de otro diálogo: fuera de su formulario, y Escape cierra solo este.
  return createPortal(
    <div onKeyDown={(e) => { if (e.key === "Escape") { e.stopPropagation(); onCerrar(); } }}>
      <Modal titulo={clienteId ? "Datos de facturación" : "Cliente nuevo"} ancho={620} onCerrar={onCerrar} onGuardar={guardar} textoGuardar={clienteId ? "Guardar" : "Dar de alta"}>
        {error && <p className="aviso error" role="alert">{error}</p>}
        <div className="rejilla">
          <Campo etiqueta="NIF" id="df_nif" ancho={2} error={errorNif}><input id="df_nif" className="mono" autoFocus autoComplete="off" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => poner({ nifFiscal: e.target.value })} /></Campo>
          <Campo etiqueta="Razón social o nombre y apellidos" id="df_nombre" ancho={4}><input id="df_nombre" autoComplete="off" value={form.nombre} onChange={(e) => poner({ nombre: e.target.value })} /></Campo>
          {yaEs.map((r) => (
            <div key={r.id} className="campo ancho-6">
              <p className="aviso" role="status">
                <span>Cliente existente: {r.nombreComercial || r.nombre}{r.codigo && ` (${r.codigo})`}.</span>
                <button type="button" className="btn small secondary" onClick={() => void api.get<Cliente>(`/clientes/${r.id}`).then(onHecho).catch((e: Error) => setError(e.message))}>Seleccionar</button>
              </p>
            </div>
          ))}
          <Campo etiqueta="Domicilio" id="df_calle" ancho={6}><input id="df_calle" autoComplete="off" value={form.calle} onChange={(e) => poner({ calle: e.target.value })} /></Campo>
          <Campo etiqueta="Código postal" id="df_cp" ancho={2}>
            <input id="df_cp" inputMode="numeric" autoComplete="off" value={form.codigoPostal}
              onChange={(e) => { const cp = e.target.value; setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) })); }} />
          </Campo>
          <Campo etiqueta="Población" id="df_poblacion" ancho={4}><input id="df_poblacion" autoComplete="off" value={form.poblacion} onChange={(e) => poner({ poblacion: e.target.value })} /></Campo>
          <Campo etiqueta="Provincia" id="df_provincia" ancho={3}><input id="df_provincia" autoComplete="off" value={form.provincia} onChange={(e) => poner({ provincia: e.target.value })} /></Campo>
          <Campo etiqueta="País" id="df_pais" ancho={3}><SelectorPais id="df_pais" valor={form.pais} onCambio={(pais) => poner({ pais })} /></Campo>
          <Campo etiqueta="Email" id="df_email" ancho={6}><input id="df_email" type="email" autoComplete="off" value={form.email} onChange={(e) => poner({ email: e.target.value })} /></Campo>
        </div>
      </Modal>
    </div>, document.body);
}
