import { useState } from "react";
import type { FormularioArticulo } from "../lib/articulos";
import { cantidad } from "../lib/format";
import { numeroDeTexto } from "../lib/tabla";
import { buscarPeligrosas, nombrePeligrosa, REGIMENES_ADR, unidadesMedida, useAdrArticulo, type MercanciaPeligrosa, type RegimenAdr } from "../lib/peligrosas";
import { Buscador } from "./Buscador";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioArticulo;
  onForm: (cambio: (f: FormularioArticulo) => FormularioArticulo) => void;
}

/** Fila de una mercancía peligrosa en un buscador: número, grupo de embalaje, designación y clase. */
export function FilaPeligrosa({ mercancia: m }: { mercancia: Pick<MercanciaPeligrosa, "numeroOnu" | "grupoEmbalaje" | "designacion" | "clase"> }) {
  return (
    <>
      <span className="mono codigo-mercancia">{nombrePeligrosa(m)}</span>
      <span className="descripcion-mercancia"><span>{m.designacion}</span><span className="rama">Clase {m.clase}</span></span>
    </>
  );
}

/**
 * Si el artículo es mercancía peligrosa: qué entrada de la lista del ADR es, cómo viaja y cuánta lleva cada unidad. Enseña cómo sale en
 * la carta de porte.
 */
export function AdrArticulo({ form, onForm }: Props) {
  const [elegida, setElegida] = useState<MercanciaPeligrosa | null>(null);
  const adr = useAdrArticulo({
    mercanciaPeligrosaId: form.mercanciaPeligrosaId, nombreTecnico: form.adrNombreTecnico, regimen: form.adrRegimen, cantidad: numeroDeTexto(form.adrCantidad), contaminante: form.adrContaminante,
    unidad: form.unidad, pesoNeto: numeroDeTexto(form.pesoNeto),
  });
  // Lo que se escribe es de esa mercancía: con otra se empieza de nuevo.
  const poner = (m: MercanciaPeligrosa | null) => {
    setElegida(m);
    onForm((f) => ({ ...f, mercanciaPeligrosaId: m?.id ?? "", adrNombreTecnico: "", adrRegimen: "Completo", adrCantidad: "", adrContaminante: false }));
  };
  const set = (cambio: Partial<FormularioArticulo>) => onForm((f) => ({ ...f, ...cambio }));
  const titulo = <h3 className="seccion-ficha">Mercancía peligrosa (ADR)</h3>;

  if (!form.mercanciaPeligrosaId) {
    return (
      <>
        {titulo}
        <Campo etiqueta="Número ONU o designación" id="ar_onu" ancho={4}>
          <Buscador id="ar_onu" buscar={buscarPeligrosas} onElegir={poner} etiqueta="Mercancías peligrosas encontradas" nada="No está en la lista de mercancías peligrosas." fila={(m) => <FilaPeligrosa mercancia={m} />} />
        </Campo>
      </>
    );
  }

  const m = adr?.mercancia ?? (elegida?.id === form.mercanciaPeligrosaId ? elegida : null);
  const unidad = form.unidad.trim() || "unidad";
  const regimenes = REGIMENES_ADR.filter((r) => r.valor === form.adrRegimen || r.valor === "Completo" || (r.valor === "CantidadLimitada" ? m?.admiteCantidadLimitada : m?.admiteExencion375));
  const calculada = adr?.cantidadCalculada ?? null;
  const yaContamina = m?.numeroOnu === "3077" || m?.numeroOnu === "3082";
  return (
    <>
      {titulo}
      <Campo etiqueta="Número ONU y designación" id="ar_onu" ancho={6}>
        <div className="elegido" id="ar_onu">
          <span>{m ? <FilaPeligrosa mercancia={m} /> : "Cargando…"}{m && !m.activa && <span className="pill err marca-baja">De baja</span>}</span>
          <button type="button" className="btn small secondary" onClick={() => poner(null)}>Quitar</button>
        </div>
      </Campo>
      {m && (
        <>
          <Campo etiqueta="Cómo se transporta" id="ar_adr_regimen">
            <select id="ar_adr_regimen" value={form.adrRegimen} onChange={(e) => set({ adrRegimen: e.target.value as RegimenAdr })}>
              {regimenes.map((r) => <option key={r.valor} value={r.valor}>{r.nombre}</option>)}
            </select>
            {form.adrRegimen === "CantidadLimitada" && m.cantidadLimitada && <p className="nota-campo" role="note">Como mucho, {m.cantidadLimitada} en cada envase interior.</p>}
            {form.adrRegimen === "Exento" && <p className="nota-campo" role="note">Solo en envases de hasta 5 litros o 5 kilos.</p>}
          </Campo>
          <Campo etiqueta={`${m.medida === "Litros" ? "Litros" : "Kilos"} por ${unidad}`} id="ar_adr_cantidad">
            <input id="ar_adr_cantidad" className="num" inputMode="decimal" value={form.adrCantidad} onChange={(e) => set({ adrCantidad: e.target.value })} />
            {!form.adrCantidad.trim() && calculada !== null && (
              <p className="nota-campo" role="note">Sale de su {m.medida === "Kilos" && numeroDeTexto(form.pesoNeto) === calculada ? "peso neto" : "unidad"}: {cantidad(calculada)} {unidadesMedida(m.medida)}.</p>
            )}
          </Campo>
          {(m.pideNombreTecnico || form.adrNombreTecnico) && (
            <Campo etiqueta="Nombre técnico (lo que contiene)" id="ar_adr_tecnico">
              <input id="ar_adr_tecnico" maxLength={200} value={form.adrNombreTecnico} onChange={(e) => set({ adrNombreTecnico: e.target.value })} />
            </Campo>
          )}
          {!yaContamina && (
            <div className="campo campo-casilla ancho-2">
              <label className="casilla" htmlFor="ar_adr_contaminante">
                <input id="ar_adr_contaminante" type="checkbox" checked={form.adrContaminante} onChange={(e) => set({ adrContaminante: e.target.checked })} />
                Peligrosa para el medio ambiente
              </label>
            </div>
          )}
          {adr && (
            <div className="nota-campo nota-fila nota-adr" role="note">
              {form.adrRegimen === "Completo" && <p>En la carta de porte: <strong>{adr.enCarta}</strong></p>}
              {form.adrRegimen !== "Completo" && <p>{form.adrRegimen === "Exento" ? "Va fuera del ADR: en la carta de porte sale como cualquier otro artículo." : "En la carta de porte cuenta el peso bruto de sus bultos, que llevan la marca de cantidad limitada."}</p>}
              {adr.faltan.length > 0 && <p className="mal">Falta: {adr.faltan.join(", ")}.</p>}
            </div>
          )}
        </>
      )}
    </>
  );
}
