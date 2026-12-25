import type { ReactNode } from "react";
import type { FormularioAlbaran } from "../lib/albaranesVenta";
import { CampoAlmacen, CampoCentro, CampoComercial, CampoFormaPago, CampoIncoterm, CamposDestino, type MaestrosVenta } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioAlbaran;
  poner: (cambio: Partial<FormularioAlbaran>) => void;
  maestros: MaestrosVenta;
}

/** De un albarán: el día, de dónde sale, quién lo vendió, cómo se paga y con qué referencia. */
export function CamposAlbaran({ suAlmacen = "", almacenFijo, formaPagoCliente, divisa, serie, ...suyos }: Props & {
  /** El almacén con el que se guardó: se cambia por otro, pero ya no se deja sin decir. */
  suAlmacen?: string;
  almacenFijo?: boolean;
  /** Cómo paga el cliente si no se dice otra cosa. */
  formaPagoCliente?: string | null;
  divisa: ControlDivisa;
  /** Con qué serie se numera uno nuevo, si se puede elegir. */
  serie?: ReactNode;
}) {
  const { form, poner } = suyos;
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha" id="av_fecha"><input id="av_fecha" type="date" value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
      <CampoAlmacen {...suyos} suAlmacen={suAlmacen} obligado={!!suAlmacen} fijo={almacenFijo} />
      <Campo etiqueta="Referencia" id="av_ref"><input id="av_ref" maxLength={100} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      <CampoComercial {...suyos} />
      <CampoFormaPago {...suyos} delCliente={formaPagoCliente} />
      <CampoDivisa {...suyos} divisa={divisa} />
      <CampoCentro {...suyos} />
      {serie}
    </div>
  );
}

/** Adónde va, quién lo lleva y en qué condiciones. */
export function CamposEnvio({ direcciones, ...suyos }: Props & { direcciones: string[] }) {
  return (
    <div className="rejilla">
      <CamposDestino {...suyos} direcciones={direcciones} />
      <CamposViaje {...suyos} />
    </div>
  );
}

type Viaje = Pick<FormularioAlbaran, "transportistaId" | "matricula" | "conductor" | "fechaSalida" | "fechaLlegada" | "incoterm" | "bultos" | "pesoKg">;
/** De un albarán de venta o de compra: con qué vehículo viaja la mercancía, cuándo, en qué condiciones y cuánto abulta. */
export function CamposViaje({ form, poner, maestros }: { form: Viaje; poner: (cambio: Partial<Viaje>) => void; maestros: Pick<MaestrosVenta, "transportistas"> }) {
  const transportista = maestros.transportistas.find((x) => x.id === form.transportistaId);
  const matriculas = (transportista?.vehiculos ?? []).filter((v) => v.activo).map((v) => v.matricula);
  const conductores = (transportista?.conductores ?? []).filter((c) => c.activo).map((c) => c.nombre);
  return (
    <>
      <Campo etiqueta="Matrícula" id="av_matricula" ancho={3}>
        <input id="av_matricula" maxLength={20} list="av_matriculas" value={form.matricula} onChange={(e) => poner({ matricula: e.target.value })} />
        <datalist id="av_matriculas">{matriculas.map((m) => <option key={m} value={m} />)}</datalist>
      </Campo>
      <Campo etiqueta="Conductor" id="av_conductor" ancho={3}>
        <input id="av_conductor" maxLength={120} list="av_conductores" value={form.conductor} onChange={(e) => poner({ conductor: e.target.value })} />
        <datalist id="av_conductores">{conductores.map((c) => <option key={c} value={c} />)}</datalist>
      </Campo>
      <Campo etiqueta="Salida el" id="av_salida"><input id="av_salida" type="date" value={form.fechaSalida} onChange={(e) => poner({ fechaSalida: e.target.value })} /></Campo>
      <Campo etiqueta="Llegada" id="av_llegada"><input id="av_llegada" type="date" value={form.fechaLlegada} onChange={(e) => poner({ fechaLlegada: e.target.value })} /></Campo>
      <CampoIncoterm form={form} poner={poner} />
      <Campo etiqueta="Bultos" id="av_bultos"><input id="av_bultos" type="number" min={0} step={1} className="num" value={form.bultos} onChange={(e) => poner({ bultos: e.target.value })} /></Campo>
      <Campo etiqueta="Peso en kg" id="av_peso"><input id="av_peso" type="number" min={0} step="any" className="num" value={form.pesoKg} onChange={(e) => poner({ pesoKg: e.target.value })} /></Campo>
    </>
  );
}
