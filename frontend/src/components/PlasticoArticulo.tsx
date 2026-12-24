import type { FormularioArticulo } from "../lib/articulos";
import { cantidad, eurPrecio } from "../lib/format";
import { CLAVES_PLASTICO, EUROS_POR_KG, regimenesDe, type ClavePlastico, type RegimenPlastico } from "../lib/plastico";
import { numeroDeTexto } from "../lib/tabla";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioArticulo;
  onForm: (cambio: (f: FormularioArticulo) => FormularioArticulo) => void;
}

/** El plástico que lleva el artículo y cómo tributa en el impuesto sobre los envases no reutilizables. Enseña lo que supone por unidad. */
export function PlasticoArticulo({ form, onForm }: Props) {
  const set = (cambio: Partial<FormularioArticulo>) => onForm((f) => ({ ...f, ...cambio }));
  // Un envase no puede ir exento por usarse en otra cosa: al cambiar de clase se vuelve a tributar.
  const ponerClave = (clave: ClavePlastico | "") =>
    set({ plasticoClave: clave, plasticoRegimen: clave && !regimenesDe(clave).some((r) => r.valor === form.plasticoRegimen) ? "Sujeto" : form.plasticoRegimen });
  const unidad = form.unidad.trim() || "unidad";
  const [kg, reciclado] = [numeroDeTexto(form.plasticoKg) ?? 0, numeroDeTexto(form.plasticoReciclado) ?? 0];
  const tributa = form.plasticoRegimen === "Sujeto" && kg > 0 && reciclado <= kg;
  return (
    <>
      <h3 className="seccion-ficha">Impuesto de los envases de plástico</h3>
      <Campo etiqueta="Plástico no reutilizable" id="ar_plastico" ancho={4}>
        <select id="ar_plastico" value={form.plasticoClave} onChange={(e) => ponerClave(e.target.value as ClavePlastico | "")}>
          <option value="">Sin envase de plástico</option>
          {CLAVES_PLASTICO.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
        </select>
      </Campo>
      {form.plasticoClave && (
        <>
          <Campo etiqueta={`Kilos por ${unidad}`} id="ar_plastico_kg" ancho={1}>
            <input id="ar_plastico_kg" className="num" inputMode="decimal" value={form.plasticoKg} onChange={(e) => set({ plasticoKg: e.target.value })} />
          </Campo>
          <Campo etiqueta="Reciclados (kg)" id="ar_plastico_rec" ancho={1}>
            <input id="ar_plastico_rec" className="num" inputMode="decimal" value={form.plasticoReciclado} onChange={(e) => set({ plasticoReciclado: e.target.value })} />
          </Campo>
          {(reciclado > 0 || form.plasticoCertificado) && (
            <Campo etiqueta="Certificado del plástico reciclado" id="ar_plastico_cert" ancho={3}>
              <input id="ar_plastico_cert" maxLength={120} value={form.plasticoCertificado} onChange={(e) => set({ plasticoCertificado: e.target.value })} />
              <p className="nota-campo" role="note">Entidad y número. Sin certificado, el plástico reciclado tributa igual.</p>
            </Campo>
          )}
          <Campo etiqueta="Tratamiento fiscal" id="ar_plastico_regimen" ancho={3}>
            <select id="ar_plastico_regimen" value={form.plasticoRegimen} onChange={(e) => set({ plasticoRegimen: e.target.value as RegimenPlastico })}>
              {regimenesDe(form.plasticoClave).map((r) => <option key={r.valor} value={r.valor}>{r.nombre}</option>)}
            </select>
          </Campo>
          <div className="campo campo-casilla ancho-3">
            <label className="casilla" htmlFor="ar_plastico_fab">
              <input id="ar_plastico_fab" type="checkbox" checked={form.plasticoFabricado} onChange={(e) => set({ plasticoFabricado: e.target.checked })} />
              El envase lo fabricamos nosotros
            </label>
          </div>
          {tributa && (
            <p className="nota-campo nota-fila" role="note">
              {form.plasticoFabricado
                ? <>Impuesto en factura: <strong>{eurPrecio((kg - reciclado) * EUROS_POR_KG, 6)}</strong> por {unidad}: {cantidad(kg - reciclado)} kg a 0,45 €.</>
                : <>Incluido en el precio de compra: {eurPrecio((kg - reciclado) * EUROS_POR_KG, 6)} por {unidad}. Se indica en la ficha del cliente.</>}
            </p>
          )}
        </>
      )}
    </>
  );
}
