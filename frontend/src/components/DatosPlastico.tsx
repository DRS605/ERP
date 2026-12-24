import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { DatosEmpresaPlastico } from "../lib/modelo592";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Los CIP de la empresa, cada cuánto declara y la persona de contacto que piden los modelos. */
export function DatosPlastico({ puede, onGuardado, onCerrar }: { puede: boolean; onGuardado: () => void; onCerrar: () => void }) {
  const [d, setD] = useState<DatosEmpresaPlastico | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    api.get<DatosEmpresaPlastico>("/impuesto-plastico/datos").then(setD).catch((e: Error) => setError(e.message));
  }, []);
  const set = (c: Partial<DatosEmpresaPlastico>) => setD((x) => x && { ...x, ...c });

  async function guardar() {
    await api.put("/impuesto-plastico/datos", d);
    onGuardado();
  }

  return (
    <Modal titulo="Datos del impuesto" ancho={680} onCerrar={onCerrar} onGuardar={d && puede ? guardar : undefined}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!d && !error && <p className="vacio-ficha">Cargando…</p>}
      {d && (
        <div className="rejilla">
          <Campo etiqueta="CIP como fabricante" id="dp_fab" ancho={3}>
            <input id="dp_fab" readOnly={!puede} className="mono" maxLength={13} value={d.cipFabricante ?? ""} onChange={(e) => set({ cipFabricante: e.target.value, oficinaFabricante: null })} />
            {d.oficinaFabricante && <p className="nota-campo" role="note">Oficina de {d.oficinaFabricante}.</p>}
          </Campo>
          <Campo etiqueta="CIP por las compras en la UE" id="dp_adq" ancho={3}>
            <input id="dp_adq" readOnly={!puede} className="mono" maxLength={13} value={d.cipAdquirente ?? ""} onChange={(e) => set({ cipAdquirente: e.target.value, oficinaAdquirente: null })} />
            {d.oficinaAdquirente && <p className="nota-campo" role="note">Oficina de {d.oficinaAdquirente}.</p>}
          </Campo>
          <Campo etiqueta="Periodicidad de la declaración" id="dp_mensual" ancho={3}>
            <select id="dp_mensual" disabled={!puede} value={d.mensual ? "mes" : "trimestre"} onChange={(e) => set({ mensual: e.target.value === "mes" })}>
              <option value="trimestre">Trimestral</option>
              <option value="mes">Mensual, como el IVA</option>
            </select>
          </Campo>
          <h3 className="seccion-ficha">Persona de contacto</h3>
          <Campo etiqueta="Nombre" id="dp_nombre" ancho={6}><input id="dp_nombre" readOnly={!puede} maxLength={120} value={d.contactoNombre ?? ""} onChange={(e) => set({ contactoNombre: e.target.value })} /></Campo>
          <Campo etiqueta="Teléfono" id="dp_telefono" ancho={3}><input id="dp_telefono" readOnly={!puede} type="tel" maxLength={30} value={d.contactoTelefono ?? ""} onChange={(e) => set({ contactoTelefono: e.target.value })} /></Campo>
          <Campo etiqueta="Correo" id="dp_email" ancho={3}><input id="dp_email" readOnly={!puede} type="email" maxLength={200} value={d.contactoEmail ?? ""} onChange={(e) => set({ contactoEmail: e.target.value })} /></Campo>
        </div>
      )}
    </Modal>
  );
}
