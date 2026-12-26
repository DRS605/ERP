import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { enSuCuenta, filtrosOperaciones, nombreMedio, nombreOrigen, nombreTipo, RUTA_OPERACIONES, TIPOS_OPERACION, type FiltrosOperaciones, type ListaOperaciones, type OperacionEnLista, type TipoOperacion } from "../lib/operaciones";
import { useCuentasPropias } from "./CobroDeFactura";
import { DataTable, useTabla, type Columna } from "./DataTable";

/**
 * Los cobros, los pagos y los movimientos registrados, con sus filtros.
 * @param activo Si no, no los lee.
 * @param solo Solo los de ese tipo. Null: todos.
 */
export function useOperaciones(activo: boolean, solo: TipoOperacion | null) {
  const [filtros, setFiltros] = useState<FiltrosOperaciones>(filtrosOperaciones);
  const [lista, setLista] = useState<ListaOperaciones | null>(null);
  const [error, setError] = useState("");
  const { texto, tipo, estado, cuenta, desde, hasta } = filtros;
  const consulta = consultaDe({ tipo: solo ?? tipo, texto: texto.trim(), estado, cuenta, desde, hasta });
  const cargar = useCallback(() => {
    if (!activo) return undefined;
    let vigente = true;
    api.get<ListaOperaciones>(`${RUTA_OPERACIONES}${consulta}`).then((l) => { if (vigente) { setLista({ operaciones: l?.operaciones ?? [], hayMas: !!l?.hayMas }); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [activo, consulta]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const columnas = useMemo<Columna<OperacionEnLista>[]>(() => {
    const anulada = (o: OperacionEnLista) => o.estado === "Anulada";
    const documentos = (o: OperacionEnLista) => o.documentos.join(", ") + (o.cuantosDocumentos > o.documentos.length ? ` y ${o.cuantosDocumentos - o.documentos.length} más` : "");
    // En una lista de varios tipos, lo que sale va en negativo.
    const importe = (o: OperacionEnLista) => (solo === "Cobro" || solo === "Pago" ? o.importe : enSuCuenta(o));
    return [
      { clave: "fecha", titulo: "Fecha", valor: (o) => o.fecha, render: (o) => fecha(o.fecha) },
      { clave: "numero", titulo: "Número", valor: (o) => o.numero, render: (o) => <strong className="mono entero">{o.numero}</strong> },
      ...(solo ? [] : [{ clave: "tipo", titulo: "Tipo", filtro: "opciones" as const, valor: (o: OperacionEnLista) => nombreTipo(o.tipo), render: (o: OperacionEnLista) => nombreTipo(o.tipo) }]),
      { clave: "tercero", titulo: solo === "Cobro" ? "Cliente" : solo === "Pago" ? "Proveedor" : "Cliente o proveedor", minimo: 150, valor: (o) => o.tercero ?? (o.cuantosDocumentos > 0 ? "Varios" : ""), render: (o) => o.tercero ?? (o.cuantosDocumentos > 0 ? "Varios" : "") },
      { clave: "documentos", titulo: solo ? "Documentos" : "Documentos o concepto", minimo: 150, valor: (o) => documentos(o) || (o.concepto ?? ""), render: (o) => (o.cuantosDocumentos > 0 ? <span className="mono">{documentos(o)}</span> : o.concepto) },
      { clave: "medio", titulo: "Medio de pago", filtro: "opciones", valor: (o) => nombreMedio(o.medio), render: (o) => nombreMedio(o.medio) },
      { clave: "cuenta", titulo: "Cuenta o caja", filtro: "opciones", valor: (o) => [o.cuenta, o.destino].filter(Boolean).join(" → "), render: (o) => <>{o.cuenta}{o.destino && <span className="dato-menor">A {o.destino}</span>}</> },
      { clave: "referencia", titulo: "Referencia", soloExportar: true, valor: (o) => o.referencia ?? "", render: () => null },
      { clave: "origen", titulo: "Origen", soloExportar: true, valor: (o) => nombreOrigen(o.origen), render: () => null },
      { clave: "estado", titulo: "Situación", filtro: "opciones", valor: (o) => (anulada(o) ? "Anulada" : "Registrada"), render: (o) => (anulada(o) ? <span className="pill">Anulada</span> : <span className="pill ok">Registrada</span>) },
      // Lo anulado no suma.
      { clave: "importe", titulo: "Importe", numerica: true, valor: (o) => (anulada(o) ? 0 : importe(o)), ...(solo && { suma: (t: number) => eur(t) }), render: (o) => (anulada(o) ? <s className="muted">{eur(importe(o))}</s> : <strong>{eur(importe(o))}</strong>) },
    ];
  }, [solo]);
  const operaciones = useMemo(() => lista?.operaciones ?? [], [lista]);
  const tabla = useTabla(columnas, operaciones);
  return { filtros, poner: (cambio: Partial<FiltrosOperaciones>) => setFiltros((f) => ({ ...f, ...cambio })), lista, operaciones, error, cargar, tabla };
}

/** @param conTipo Con el desplegable del tipo: donde se ven todas. */
export function ListaDeOperaciones({ operaciones: o, nombres, exportarComo, conTipo, onAbrir }: {
  operaciones: ReturnType<typeof useOperaciones>; nombres: [string, string]; exportarComo: string; conTipo?: boolean; onAbrir: (o: OperacionEnLista) => void;
}) {
  const cuentas = useCuentasPropias(true);
  const { filtros: f, poner } = o;
  return (
    <>
      <div className="acciones-lista filtros-lista">
        <input className="buscador" type="search" aria-label={`Buscar ${nombres[1]}`} placeholder="Buscar" value={f.texto} onChange={(e) => poner({ texto: e.target.value })} />
        {conTipo && (
          <select aria-label="Tipo" value={f.tipo} onChange={(e) => poner({ tipo: e.target.value as TipoOperacion | "" })}>
            <option value="">Todos los tipos</option>
            {TIPOS_OPERACION.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
          </select>
        )}
        <select aria-label="Situación" value={f.estado} onChange={(e) => poner({ estado: e.target.value as FiltrosOperaciones["estado"] })}>
          <option value="">Todas las situaciones</option><option value="Registrada">Registradas</option><option value="Anulada">Anuladas</option>
        </select>
        {cuentas.length > 0 && (
          <select aria-label="Cuenta bancaria" value={f.cuenta} onChange={(e) => poner({ cuenta: e.target.value })}>
            <option value="">Todas las cuentas</option>
            {cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}
          </select>
        )}
        <label className="entre-fechas">Desde <input type="date" value={f.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
        <label className="entre-fechas">Hasta <input type="date" value={f.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
      </div>
      {o.error && <p className="aviso error" role="alert">{o.error}</p>}
      {o.lista === null && !o.error && <p className="muted">Cargando…</p>}
      {o.lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
      {o.lista && (
        <div className="tarjeta-lista">
          <DataTable tabla={o.tabla} nombres={nombres} exportarComo={exportarComo} claveFila={(x) => x.id} onFila={onAbrir} vacio={`Sin ${nombres[1]} en ese periodo.`} />
        </div>
      )}
    </>
  );
}
