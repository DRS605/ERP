import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { sinAplicar, type ClienteDeTarifa, type Tarifa } from "../lib/tarifas";
import type { Cliente, Opcion } from "../lib/tipos";
import { Confirmacion } from "./BajaTercero";
import { DataTable, useTabla, type Columna } from "./DataTable";
import { Modal } from "./Modal";

const alternar = (elegidos: Set<string>, id: string) => {
  const n = new Set(elegidos);
  if (!n.delete(id)) n.add(id);
  return n;
};

/** Casilla de cada fila para elegir varias. */
const columnaElegir = <T extends { id: string; nombre: string }>(elegidos: Set<string>, onElegir: (id: string) => void): Columna<T> => ({
  clave: "elegir", titulo: "",
  render: (c) => <input type="checkbox" className="casilla-fila" aria-label={`Elegir ${c.nombre}`} checked={elegidos.has(c.id)} onClick={(e) => e.stopPropagation()} onChange={() => onElegir(c.id)} />,
});

const dondeLaTiene = (c: ClienteDeTarifa) => (c.soloEnEstaEmpresa ? "Solo en esta empresa" : c.otraTarifaId ? "En su ficha; aquí lleva otra" : "En su ficha");
const cuantosClientes = (n: number) => (n === 1 ? "1 cliente" : `${n} clientes`);

/** Los clientes que tienen la tarifa, y ponérsela o quitársela a varios a la vez. */
export function ClientesDeTarifa({ tarifa, clientes, error, onAbrir, onCambio }: { tarifa: Tarifa; clientes: ClienteDeTarifa[] | null; error: string; onAbrir?: (id: string) => void; onCambio: () => void }) {
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<"poner" | "quitar" | null>(null);
  const [aviso, setAviso] = useState("");
  const puede = sesion.tienePermiso("cliente.gestionar");

  const columnas: Columna<ClienteDeTarifa>[] = [
    ...(puede ? [columnaElegir<ClienteDeTarifa>(elegidos, (id) => setElegidos((s) => alternar(s, id)))] : []),
    { clave: "codigo", titulo: "Código", valor: (c) => c.codigo ?? "", render: (c) => <span className="mono">{c.codigo}</span> },
    { clave: "nombre", titulo: "Cliente", valor: (c) => c.nombre, render: (c) => <>{c.nombre}{!c.activo && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "nif", titulo: "NIF", valor: (c) => c.nif ?? "", render: (c) => <span className="mono">{c.nif}</span> },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: (c) => c.tipo ?? "", render: (c) => c.tipo ?? "" },
    { clave: "poblacion", titulo: "Población", valor: (c) => c.poblacion ?? "", render: (c) => c.poblacion ?? "" },
    { clave: "donde", titulo: "Dónde", filtro: "opciones", valor: dondeLaTiene, render: dondeLaTiene },
  ];
  const tabla = useTabla(columnas, clientes ?? []);

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!clientes) return <p className="vacio-ficha">Cargando…</p>;

  async function quitar() {
    const r = await api.post<{ clientes: number }>(`/tarifas/${tarifa.id}/clientes/quitar`, { clienteIds: [...elegidos] });
    setDialogo(null);
    setElegidos(new Set());
    setAviso(`Quitada a ${cuantosClientes(r?.clientes ?? 0)}.`);
    onCambio();
  }

  return (
    <>
      {puede && (
        <div className="acciones-lista acciones-pestana">
          {!sinAplicar(tarifa).startsWith("De baja") && <button type="button" className="btn small" onClick={() => { setAviso(""); setDialogo("poner"); }}>+ Poner a clientes</button>}
          {elegidos.size > 0 && <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("quitar"); }}>Quitar a {cuantosClientes(elegidos.size)}</button>}
        </div>
      )}
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      {tarifa.esDefecto && <p className="nota-campo">Además de estos, se aplica a todos los que no tienen una tarifa.</p>}
      <DataTable tabla={tabla} nombres={["cliente", "clientes"]} exportarComo="clientes-tarifa" claveFila={(c) => c.id} onFila={onAbrir && ((c) => onAbrir(c.id))} vacio="Ningún cliente la tiene." />
      {dialogo === "poner" && (
        <PonerTarifa tarifa={tarifa} onCerrar={() => setDialogo(null)}
          onPuesta={(mensaje) => {
            setDialogo(null);
            setAviso(mensaje);
            onCambio();
          }} />
      )}
      {dialogo === "quitar" && (
        <Confirmacion titulo={`Quitar «${tarifa.nombre}» a ${cuantosClientes(elegidos.size)}`} textoAceptar="Quitar" onAceptar={quitar} onCancelar={() => setDialogo(null)}>
          Se quita de su ficha y de esta empresa. Pasan a la tarifa por defecto o, si no hay, al precio de la ficha de cada artículo.
        </Confirmacion>
      )}
    </>
  );
}

function PonerTarifa({ tarifa, onCerrar, onPuesta }: { tarifa: Tarifa; onCerrar: () => void; onPuesta: (mensaje: string) => void }) {
  const [clientes, setClientes] = useState<Cliente[] | null>(null);
  const [tarifas, setTarifas] = useState<Opcion[]>([]);
  const [zonas, setZonas] = useState<Opcion[]>([]);
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [error, setError] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  // La que es solo de una empresa solo se puede poner en ella.
  const [alcance, setAlcance] = useState(tarifa.empresaId ? "una" : "todas");
  useEffect(() => {
    const opciones = (ruta: string) => api.get<Opcion[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as Opcion[]);
    api.get<Cliente[]>("/clientes").then((l) => setClientes(l ?? [])).catch((e: Error) => setError(e.message));
    opciones("/tarifas").then(setTarifas);
    opciones("/zonas-reparto").then(setZonas);
    opciones("/comerciales").then(setComerciales);
  }, []);

  const columnas: Columna<Cliente>[] = useMemo(() => {
    const nombreDe = (lista: Opcion[], id?: string | null) => lista.find((o) => o.id === id)?.nombre ?? "";
    const columna = (clave: string, titulo: string, valor: (c: Cliente) => string, opciones = true): Columna<Cliente> => ({ clave, titulo, filtro: opciones ? "opciones" : undefined, valor, render: valor });
    return [
      columnaElegir<Cliente>(elegidos, (id) => setElegidos((s) => alternar(s, id))),
      { clave: "codigo", titulo: "Código", valor: (c) => c.codigo ?? "", render: (c) => <span className="mono">{c.codigo}</span> },
      columna("nombre", "Cliente", (c) => c.nombre, false),
      columna("tipo", "Tipo", (c) => c.tipo ?? ""),
      columna("zona", "Zona", (c) => nombreDe(zonas, c.zonaRepartoId)),
      columna("comercial", "Comercial", (c) => nombreDe(comerciales, c.comercialId)),
      columna("poblacion", "Población", (c) => c.poblacion ?? "", false),
      columna("tarifa", "Tarifa en su ficha", (c) => nombreDe(tarifas, c.tarifaId)),
    ];
  }, [elegidos, tarifas, zonas, comerciales]);
  const tabla = useTabla(columnas, clientes ?? []);
  const visibles = tabla.visibles.map((c) => c.id);
  const todos = visibles.length > 0 && visibles.every((id) => elegidos.has(id));

  async function poner() {
    if (elegidos.size === 0) throw new Error("Elige al menos un cliente.");
    const r = await api.post<{ clientes: number }>(`/tarifas/${tarifa.id}/clientes`, { clienteIds: [...elegidos], soloEmpresa: alcance === "una" });
    const n = r?.clientes ?? 0;
    onPuesta(n === 0 ? "Ya la tenían todos." : `Puesta a ${cuantosClientes(n)}.${n < elegidos.size ? ` ${elegidos.size - n === 1 ? "Otro ya la tenía" : `Otros ${elegidos.size - n} ya la tenían`}.` : ""}`);
  }

  return (
    <Modal titulo={`Poner «${tarifa.nombre}» a clientes`} ancho={1060} textoGuardar={elegidos.size > 0 ? `Poner a ${cuantosClientes(elegidos.size)}` : "Poner"} onGuardar={poner} onCerrar={onCerrar}>
      <div className="acciones-lista acciones-pestana">
        <label className="fecha-filtro" htmlFor="tp_alcance">Ponerla en</label>
        <select id="tp_alcance" value={alcance} disabled={!!tarifa.empresaId} onChange={(e) => setAlcance(e.target.value)}>
          <option value="todas">Su ficha: todas las empresas</option>
          <option value="una">Solo {sesion.empresa?.razonSocial ?? "esta empresa"}</option>
        </select>
        <button type="button" className="btn small secondary" disabled={visibles.length === 0}
          onClick={() => setElegidos((s) => { const n = new Set(s); visibles.forEach((id) => (todos ? n.delete(id) : n.add(id))); return n; })}>
          {todos ? "Quitar los que se ven" : `Elegir los que se ven (${visibles.length})`}
        </button>
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {!clientes && !error && <p className="vacio-ficha">Cargando…</p>}
      {clientes && <DataTable tabla={tabla} nombres={["cliente", "clientes"]} claveFila={(c) => c.id} onFila={(c) => setElegidos((s) => alternar(s, c.id))} vacio="No hay clientes." />}
    </Modal>
  );
}
