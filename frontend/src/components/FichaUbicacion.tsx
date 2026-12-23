import { useState } from "react";
import { AYUDA_UBICACION, cuerpoUbicacion, formularioUbicacionDe, TIPOS_UBICACION, type ComunesUbicacion, type FormularioUbicacion, type TipoUbicacion, type UbicacionCompleta } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { ContenidoDeAlmacen } from "./ContenidoDeAlmacen";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Tipo, capacidad y observaciones: lo que se pone igual en una ubicación que en una serie. */
export function CamposComunes<F extends ComunesUbicacion>({ prefijo, form, onCambio }: { prefijo: string; form: F; onCambio: (cambio: Partial<ComunesUbicacion>) => void }) {
  return (
    <>
      <Campo etiqueta="Tipo" id={`${prefijo}_tipo`} ancho={3}>
        <select id={`${prefijo}_tipo`} value={form.tipo} onChange={(e) => onCambio({ tipo: e.target.value as TipoUbicacion })}>
          {TIPOS_UBICACION.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
        </select>
        {AYUDA_UBICACION[form.tipo] && <p className="nota-campo">{AYUDA_UBICACION[form.tipo]}</p>}
      </Campo>
      <Campo etiqueta="Kilos que aguanta" id={`${prefijo}_kg`} ancho={1}><input id={`${prefijo}_kg`} className="num" inputMode="decimal" autoComplete="off" value={form.cargaMaximaKg} onChange={(e) => onCambio({ cargaMaximaKg: e.target.value })} /></Campo>
      <Campo etiqueta="Palés" id={`${prefijo}_pal`} ancho={1}><input id={`${prefijo}_pal`} className="num" inputMode="decimal" autoComplete="off" value={form.capacidadPales} onChange={(e) => onCambio({ capacidadPales: e.target.value })} /></Campo>
      <Campo etiqueta="Volumen (m³)" id={`${prefijo}_m3`} ancho={1}><input id={`${prefijo}_m3`} className="num" inputMode="decimal" autoComplete="off" value={form.volumenM3} onChange={(e) => onCambio({ volumenM3: e.target.value })} /></Campo>
    </>
  );
}

interface Props {
  almacenId: string;
  /** La que se edita; null para darla de alta. */
  ubicacion: UbicacionCompleta | null;
  puede: boolean;
  onCerrar: () => void;
  onGuardada: (codigo: string) => void;
}

/** Una ubicación: su código (el de su etiqueta), dónde está, de qué tipo es, cuánto cabe y lo que hay ahora en ella. */
export function FichaUbicacion({ almacenId, ubicacion, puede, onCerrar, onGuardada }: Props) {
  const [form, setForm] = useState<FormularioUbicacion>(() => formularioUbicacionDe(ubicacion));
  const poner = (cambio: Partial<FormularioUbicacion>) => setForm((f) => ({ ...f, ...cambio }));
  const tramo = (campo: "zona" | "pasillo" | "estanteria" | "altura" | "hueco", etiqueta: string) => (
    <Campo etiqueta={etiqueta} id={`ub_${campo}`} ancho={1}><input id={`ub_${campo}`} maxLength={20} value={form[campo]} onChange={(e) => poner({ [campo]: e.target.value })} /></Campo>
  );

  async function guardar() {
    const cuerpo = cuerpoUbicacion(form);
    if (ubicacion) await api.put(`/inventario/ubicaciones/${ubicacion.id}`, cuerpo);
    else await api.post("/inventario/ubicaciones", { ...cuerpo, almacenId });
    onGuardada(cuerpo.codigo);
  }

  return (
    <Modal titulo={ubicacion ? `Ubicación ${ubicacion.codigo}` : "Nueva ubicación"} ancho={820} onGuardar={puede ? guardar : undefined} onCerrar={onCerrar}>
      {ubicacion?.bloqueada && <p className="aviso error" role="note">Bloqueada{ubicacion.bloqueadaDesde && ` desde el ${fecha(ubicacion.bloqueadaDesde)}`}: {ubicacion.motivoBloqueo}</p>}
      <div className="rejilla">
        <Campo etiqueta="Código" id="ub_codigo"><input id="ub_codigo" className="mono" maxLength={40} value={form.codigo} onChange={(e) => poner({ codigo: e.target.value })} /></Campo>
        <Campo etiqueta="Nombre" id="ub_nombre" ancho={4}><input id="ub_nombre" maxLength={120} value={form.nombre} onChange={(e) => poner({ nombre: e.target.value })} /></Campo>
        {tramo("zona", "Zona")}{tramo("pasillo", "Pasillo")}{tramo("estanteria", "Estantería")}{tramo("altura", "Altura")}{tramo("hueco", "Hueco")}
        <Campo etiqueta="Recorrido" id="ub_orden" ancho={1}><input id="ub_orden" className="num" inputMode="numeric" autoComplete="off" value={form.ordenPicking} onChange={(e) => poner({ ordenPicking: e.target.value })} /></Campo>
        <div className="campo ancho-6"><p className="nota-campo">El recorrido es el orden en que se pasa por ella al preparar un pedido: primero la de número más bajo.</p></div>
        <CamposComunes prefijo="ub" form={form} onCambio={poner} />
        <Campo etiqueta="Observaciones" id="ub_obs" ancho={6}><textarea id="ub_obs" rows={2} maxLength={500} value={form.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      </div>
      {ubicacion && (
        <>
          <h3 className="seccion-ficha">Lo que hay</h3>
          <ContenidoDeAlmacen almacenId={almacenId} ubicacionId={ubicacion.id} />
        </>
      )}
    </Modal>
  );
}
