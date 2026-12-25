import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { ESTANDAR, IMPRESOS, terceroDe, useDisenos, type AsignacionDiseno, type TipoImpreso } from "../lib/disenosImpresos";
import { sesion } from "../lib/sesion";
import { SelectorDiseno } from "./AsignacionDisenos";
import { Campo } from "./Ficha";

type Elegidos = Partial<Record<TipoImpreso, string>>;
type Titular = "Cliente" | "Proveedor" | "Serie";
const deQuien = { Cliente: (a: AsignacionDiseno) => a.clienteId, Proveedor: (a: AsignacionDiseno) => a.proveedorId, Serie: (a: AsignacionDiseno) => a.serieId };

/** Con qué diseño se imprimen los documentos de un cliente, de un proveedor o de una serie, en la empresa activa. Se guarda con su ficha. */
export function useDisenosAsignados(ambito: Titular, id: string | null | undefined) {
  const { disenos } = useDisenos();
  const [form, setForm] = useState<Elegidos>({});
  const guardados = useRef<Elegidos>({});
  const editado = useRef(false);
  const puede = sesion.tienePermiso("impreso.disenar");

  useEffect(() => {
    editado.current = false;
    guardados.current = {};
    setForm({});
    if (!id) return;
    let vigente = true;
    api.get<AsignacionDiseno[]>(`/disenos-impresos/asignaciones${ambito === "Cliente" ? `?clienteId=${id}` : ambito === "Proveedor" ? `?proveedorId=${id}` : ""}`).then((l) => {
      if (!vigente) return;
      const suyos = (Array.isArray(l) ? l : []).filter((a) => a.ambito === ambito && deQuien[ambito](a) === id);
      guardados.current = Object.fromEntries(suyos.map((a) => [a.tipo, a.disenoId ?? ESTANDAR])) as Elegidos;
      if (!editado.current) setForm(guardados.current);
    }).catch(() => undefined);
    return () => { vigente = false; };
  }, [ambito, id]);

  const poner = (tipo: TipoImpreso, valor: string) => {
    editado.current = true;
    setForm((f) => ({ ...f, [tipo]: valor }));
  };

  /** Guarda los que hayan cambiado, con su titular ya guardado. */
  async function guardar(suId: string) {
    if (!puede) return;
    for (const { tipo } of IMPRESOS) {
      const quiere = form[tipo] ?? "";
      if ((guardados.current[tipo] ?? "") === quiere) continue;
      await api.put("/disenos-impresos/asignaciones", {
        tipo, serieId: ambito === "Serie" ? suId : null, clienteId: ambito === "Cliente" ? suId : null, proveedorId: ambito === "Proveedor" ? suId : null, disenoId: !quiere || quiere === ESTANDAR ? null : quiere, quitar: !quiere,
      });
      guardados.current = { ...guardados.current, [tipo]: quiere };
    }
    editado.current = false;
  }

  return { ambito, disenos: disenos ?? [], form, puede, poner, guardar };
}
export type EstadoDisenosAsignados = ReturnType<typeof useDisenosAsignados>;

/** El diseño de los documentos de una serie. Sin diseños propios en la empresa no hay nada que elegir. */
export function CampoDisenoSerie({ estado, documento, id }: { estado: EstadoDisenosAsignados; documento: string; id: string }) {
  const suyo = IMPRESOS.find((i) => (i.series as readonly string[]).includes(documento));
  if (!suyo || !(estado.form[suyo.tipo] || estado.disenos.some((d) => d.tipo === suyo.tipo))) return null;
  return (
    <Campo etiqueta="Diseño de impreso" id={id}>
      <SelectorDiseno id={id} tipo={suyo.tipo} disenos={estado.disenos} valor={estado.form[suyo.tipo] ?? ""} vacio="Según empresa" disabled={!estado.puede} onCambio={(v) => estado.poner(suyo.tipo, v)} />
    </Campo>
  );
}

/** Los diseños de los documentos de un cliente o de un proveedor. Sin diseños propios en la empresa no hay nada que elegir. */
export function SeccionDisenos({ estado, prefijo }: { estado: EstadoDisenosAsignados; prefijo: string }) {
  const { ambito, disenos, form, puede, poner } = estado;
  const tipos = IMPRESOS.filter((i) => terceroDe(i.tipo) === ambito).filter((i) => form[i.tipo] || disenos.some((d) => d.tipo === i.tipo));
  if (tipos.length === 0) return null;
  return (
    <>
      <h3 className="seccion-ficha">Diseño de los impresos</h3>
      <table className="tabla-ficha tabla-series" aria-label="Diseño de los impresos">
        <thead><tr><th scope="col">Documento</th><th scope="col">Diseño</th></tr></thead>
        <tbody>
          {tipos.map((i) => (
            <tr key={i.tipo}>
              <td><label htmlFor={`${prefijo}_diseno_${i.tipo}`}>{i.nombre}</label></td>
              <td><SelectorDiseno id={`${prefijo}_diseno_${i.tipo}`} tipo={i.tipo} disenos={disenos} valor={form[i.tipo] ?? ""} vacio="Según empresa" disabled={!puede} onCambio={(v) => poner(i.tipo, v)} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
