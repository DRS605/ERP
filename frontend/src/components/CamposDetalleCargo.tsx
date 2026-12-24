import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { cuentaParaComision, type DatosCargo, type DetalleCargo } from "../lib/cargosVenta";
import { describirCuenta, type CuentaElegible } from "../lib/cuentasContables";
import { sesion } from "../lib/sesion";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  id: string;
  /** De qué cargo son, si hay varios a la vista. */
  que?: string;
  valor: DetalleCargo & Pick<DatosCargo, "destino" | "esAbono">;
  onCambio: (cambio: DetalleCargo) => void;
  /** Uno guardado para otras veces: el justificante es de cada documento. */
  deSiempre?: boolean;
}
interface Proveedor { id: string; nombre: string; codigo?: string | null; activo?: boolean }

/** Lo que se dice de un cargo o abono además de cuánto es. */
export const queSeDice = (c: Pick<DatosCargo, "destino">) => (c.destino === "Suplido" ? "Justificante, acreedor y cuenta" : "Acreedor, cuenta y comisión");

/** Lo que un cargo o abono tiene de puertas adentro: a quién se lo paga la empresa, en qué cuenta va y si cuenta para la comisión. Y de un suplido, con qué se justifica. */
export function CamposDetalleCargo({ id, que, valor, onCambio, deSiempre }: Props) {
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [plan, setPlan] = useState<CuentaElegible[]>([]);
  const suplido = valor.destino === "Suplido";
  useEffect(() => {
    let vigente = true;
    api.get<Proveedor[]>("/proveedores").then((l) => vigente && setProveedores(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => { vigente = false; };
  }, []);
  useEffect(() => {
    let vigente = true;
    if (sesion.tienePermiso("contabilidad.leer")) {
      api.get<CuentaElegible[]>(`/contabilidad/${suplido ? "cuentas-suplido" : "cuentas-articulo"}`).then((l) => vigente && setPlan(Array.isArray(l) ? l : [])).catch(() => undefined);
    }
    return () => { vigente = false; };
  }, [suplido]);

  // Uno que se dio de baja después sigue siendo el suyo.
  const opciones = useMemo(() => (valor.acreedorId && !proveedores.some((p) => p.id === valor.acreedorId)
    ? [...proveedores, { id: valor.acreedorId, nombre: valor.acreedorNombre || "Proveedor", activo: proveedores.length === 0 }] : proveedores), [proveedores, valor.acreedorId, valor.acreedorNombre]);
  const cuenta = valor.cuenta?.trim() ?? "";
  const nombre = cuenta.length >= 3 && plan.length > 0 ? (describirCuenta(cuenta, plan)?.nombre ?? "No está en el plan ni cuelga de ninguna de sus cuentas") : "";
  return (
    <div className="rejilla detalle-cargo" role="group" aria-label={que ? `${queSeDice(valor)} de ${que}` : queSeDice(valor)}>
      {suplido && !deSiempre && (
        <Campo etiqueta="Factura o recibo a nombre del cliente" id={`${id}_justificante`} ancho={3}>
          <input id={`${id}_justificante`} maxLength={60} value={valor.justificante ?? ""} onChange={(e) => onCambio({ justificante: e.target.value })} />
        </Campo>
      )}
      <Campo etiqueta={suplido ? "Se le pagó a" : valor.esAbono ? "Lo abona" : "Se le paga a"} id={`${id}_acreedor`} ancho={3}>
        <SelectorMaestro id={`${id}_acreedor`} valor={valor.acreedorId ?? ""} opciones={opciones} vacioTexto="Nadie"
          onCambio={(v) => onCambio({ acreedorId: v || null, acreedorNombre: opciones.find((p) => p.id === v)?.nombre ?? null })} />
      </Campo>
      {(suplido || valor.destino === "Aparte") && (
        <Campo etiqueta="Cuenta contable" id={`${id}_cuenta`} ancho={3}>
          <input id={`${id}_cuenta`} className="mono" inputMode="numeric" maxLength={12} list={`${id}_plan`} value={valor.cuenta ?? ""} onChange={(e) => onCambio({ cuenta: e.target.value })} />
          <datalist id={`${id}_plan`}>{(suplido ? ["5", "4"] : ["7", "6"]).flatMap((g) => plan.filter((c) => c.codigo.startsWith(g))).map((c) => <option key={c.codigo} value={c.codigo}>{c.nombre}</option>)}</datalist>
          {(nombre || suplido) && <span className="nota-campo">{nombre || "Sin otra, la 555 «Partidas pendientes de aplicación»"}</span>}
        </Campo>
      )}
      {cuentaParaComision(valor) && (
        <label className="casilla campo ancho-6">
          <input type="checkbox" checked={!valor.sinComision} onChange={(e) => onCambio({ sinComision: !e.target.checked })} />
          Cuenta para la comisión del comercial
        </label>
      )}
    </div>
  );
}
