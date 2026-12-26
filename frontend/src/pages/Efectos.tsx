import { useCallback, useEffect, useMemo, useState } from "react";
import { useCuentasPropias } from "../components/CobroDeFactura";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DevolverEfectos, LiquidarEfectos, RenovarEfectos } from "../components/DialogosEfecto";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import {
  colorEfecto, consultaEfectos, ESTADOS_EFECTO, filtrosEfectos, gestionaEfectos, nombreClase, prepararEfecto, RUTA_EFECTOS, seDevuelve, seLiquida, seRenueva, sumaDe, type Efecto, type Efectos as Lista, type EstadoEfecto,
  type FiltrosEfectos,
} from "../lib/efectos";
import { eur, fecha } from "../lib/format";
import type { SentidoCartera } from "../lib/operaciones";
import { RutaFicha, useAnotarConsulta, useConsulta, useFichaDeLista } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { FichaEfecto } from "./FichaEfecto";
import { NuevoEfecto } from "./NuevoEfecto";

/** Los pagarés, los cheques y las letras, recibidos de clientes o emitidos a proveedores. Cada uno se abre a página completa (/efectos/{id}). */
export function Efectos() {
  const toast = useToast();
  const consulta = useConsulta();
  const [sentido, setSentido] = useState<SentidoCartera>(consulta.get("sentido") === "Pago" || !consultaEfectos("Cobro") ? "Pago" : "Cobro");
  const compra = sentido === "Pago";
  const [f, setFiltros] = useState<FiltrosEfectos>(filtrosEfectos);
  const [lista, setLista] = useState<Lista | null>(null);
  const [error, setError] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<"liquidar" | "devolver" | "renovar" | null>(null);
  const cuentas = useCuentasPropias(true);
  const [puede, ve, ambos] = [gestionaEfectos(sentido), consultaEfectos(sentido), consultaEfectos("Cobro") && consultaEfectos("Pago")];
  const poner = (cambio: Partial<FiltrosEfectos>) => setFiltros((x) => ({ ...x, ...cambio }));

  const filtro = consultaDe({ sentido, ...f, texto: f.texto.trim() });
  const cargar = useCallback(() => {
    if (!ve) return undefined;
    let vigente = true;
    api.get<Lista>(`${RUTA_EFECTOS}${filtro}`).then((l) => { if (vigente) { setLista(l?.efectos ? l : null); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [filtro, ve]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, f.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  const filas = useMemo(() => lista?.efectos ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && filas, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  useAnotarConsulta(compra && !ficha?.registro ? "?sentido=Pago" : "");
  const cambiar = (s: SentidoCartera) => { if (s !== sentido) { setSentido(s); setLista(null); setElegidos(new Set()); } };

  const marcar = useCallback((claves: string[], marcado: boolean) => setElegidos((e) => marcarFilas(e, claves, marcado)), []);
  const marcados = useMemo(() => filas.filter((e) => elegidos.has(e.id)), [filas, elegidos]);
  const columnas = useMemo<Columna<Efecto>[]>(() => {
    const claves = (l: Efecto[]) => l.filter((e) => seDevuelve(e) || seRenueva(e)).map((e) => e.id);
    return [
      ...(!puede ? [] : [{
        clave: "marca", titulo: "", cabecera: (v: Efecto[]) => <MarcaFilas claves={claves(v)} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" />,
        render: (e: Efecto) => claves([e]).length > 0 && <span onClick={(x) => x.stopPropagation()}><MarcaFilas claves={[e.id]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${e.nombre}`} /></span>,
      }]),
      { clave: "vencimiento", titulo: "Vencimiento", valor: (e) => e.vencimiento, render: (e) => fecha(e.vencimiento) },
      { clave: "numero", titulo: "Número", valor: (e) => e.numero, render: (e) => <><strong className="mono entero">{e.numero}</strong><span className="dato-menor">{nombreClase(e.clase)}</span></> },
      { clave: "clase", titulo: "Documento", soloExportar: true, valor: (e) => nombreClase(e.clase), render: () => null },
      { clave: "registro", titulo: "Registro", soloExportar: true, valor: (e) => e.registro, render: () => null },
      { clave: "tercero", titulo: compra ? "Proveedor" : "Cliente", minimo: 170, valor: (e) => e.tercero, render: (e) => e.tercero },
      { clave: "documentos", titulo: "Facturas", valor: (e) => e.documentos, render: (e) => <span className="mono dos-lineas">{e.documentos}</span> },
      { clave: "fecha", titulo: compra ? "Emisión" : "Recepción", valor: (e) => e.fecha, render: (e) => fecha(e.fecha) },
      { clave: "entidad", titulo: "Entidad", soloExportar: compra, valor: (e) => e.entidad ?? "", render: (e) => e.entidad },
      { clave: "cuenta", titulo: compra ? "Cuenta de cargo" : "Cuenta de ingreso", soloExportar: !compra, filtro: "opciones", valor: (e) => e.cuenta ?? "", render: (e) => e.cuenta },
      {
        clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (e) => e.situacion,
        render: (e) => <><span className={`pill entero ${colorEfecto(e)}`}>{e.situacion}{e.diasVencido > 0 && ` ${e.diasVencido} d`}</span>{e.estado === "Devuelto" && e.motivoDevolucion && <span className="dato-menor">{e.motivoDevolucion}</span>}{compra && e.estado === "EnCartera" && !e.fechaEntrega && <span className="dato-menor">Sin entregar</span>}</>,
      },
      // Lo anulado y lo renovado no suma.
      {
        clave: "importe", titulo: "Importe", numerica: true, suma: (t) => eur(t), valor: (e) => (e.estado === "Anulado" || e.estado === "Renovado" ? 0 : e.importe),
        render: (e) => (e.estado === "Anulado" || e.estado === "Renovado" ? <s className="muted">{eur(e.importe)}</s> : <strong>{eur(e.importe)}</strong>),
      },
    ];
  }, [compra, puede, elegidos, marcar]);
  const tabla = useTabla(columnas, filas);

  if (!ve) return <div><h1>Pagarés y cheques</h1><p className="aviso" role="note">No tienes permiso para consultar los pagarés y los cheques.</p></div>;
  const hecho = (aviso: string) => { setDialogo(null); setElegidos(new Set()); toast(aviso, "ok"); cargar(); };
  const delMismo = new Set(marcados.map((e) => e.terceroId ?? e.tercero)).size === 1;
  return (
    <>
      <RutaFicha base="/efectos" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaEfecto key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} onAbrir={(id) => abrir({ id })} onSentido={setSentido} />
        </FichaEnPagina>
      ) : ficha && puede ? (
        <FichaEnPagina>
          <NuevoEfecto key={`${ficha.apertura}-${sentido}`} sentido={sentido} onCerrar={cerrar} onHechos={(e) => {
            toast(e.length === 1 ? `${e[0].nombre} registrado.` : `${e.length} documentos registrados.`, "ok"); cargar();
            if (e.length === 1) abrir({ id: e[0].id }); else cerrar();
          }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Pagarés y cheques</h1>
            <div className="acciones-lista">
              {ambos && (
                <div className="segmentado" role="group" aria-label="Mostrar">
                  <button type="button" className={compra ? "" : "activo"} aria-pressed={!compra} onClick={() => cambiar("Cobro")}>Recibidos</button>
                  <button type="button" className={compra ? "activo" : ""} aria-pressed={compra} onClick={() => cambiar("Pago")}>Emitidos</button>
                </div>
              )}
              {puede && <button type="button" className="btn small" onClick={() => { prepararEfecto(sentido, []); abrir(null); }}>+ Nuevo {compra ? "emitido" : "recibido"}</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar pagarés y cheques" placeholder="Buscar" value={f.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Situación" value={f.estado} onChange={(e) => poner({ estado: e.target.value as "" | EstadoEfecto })}>
              <option value="">Todas las situaciones</option>{ESTADOS_EFECTO(sentido).map((s) => <option key={s.valor} value={s.valor}>{s.nombre}</option>)}
            </select>
            {cuentas.length > 0 && (
              <select aria-label="Cuenta bancaria" value={f.cuenta} onChange={(e) => poner({ cuenta: e.target.value })}><option value="">Todas las cuentas</option>{cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}</select>
            )}
            <label className="entre-fechas">Vencimiento desde <input type="date" value={f.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={f.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            {lista && lista.enCartera > 0 && <span className={`pill ${lista.vencido > 0 ? "warn" : ""}`}>{compra ? "Pendiente de cargo" : "En cartera"}: {eur(lista.enCartera)}{lista.vencido > 0 && `, vencido ${eur(lista.vencido)}`}</span>}
          </div>
          {marcados.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los efectos seleccionados">
              <strong>{marcados.length} {marcados.length === 1 ? "seleccionado" : "seleccionados"} · {eur(sumaDe(marcados))}</strong>
              {marcados.every(seLiquida) && <button type="button" className="btn small" onClick={() => setDialogo("liquidar")}>{compra ? "Registrar cargo" : "Registrar cobro"}</button>}
              {marcados.every(seDevuelve) && <button type="button" className="btn small secondary" onClick={() => setDialogo("devolver")}>Registrar devolución</button>}
              {delMismo && marcados.every(seRenueva) && <button type="button" className="btn small secondary" onClick={() => setDialogo("renovar")}>Renovar</button>}
              <button type="button" className="btn small ghost" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["efecto", "efectos"]} exportarComo={compra ? "efectos-emitidos" : "efectos-recibidos"} claveFila={(e) => e.id} onFila={(e) => abrir({ id: e.id })} vacio={f.estado === "EnCartera" ? (compra ? "Sin efectos pendientes de cargo." : "Sin efectos en cartera.") : "Sin efectos."} />
            </div>
          )}
        </div>
      )}
      {dialogo === "liquidar" && marcados.length > 0 && <LiquidarEfectos efectos={marcados} onCerrar={() => setDialogo(null)} onHecho={(e) => hecho(compra ? (e.length === 1 ? "Cargo registrado." : `${e.length} cargos registrados.`) : e.length === 1 ? "Cobro registrado." : `${e.length} cobros registrados.`)} />}
      {dialogo === "devolver" && marcados.length > 0 && <DevolverEfectos efectos={marcados} onCerrar={() => setDialogo(null)} onHecho={(e) => hecho(e.length === 1 ? "Devolución registrada." : `${e.length} devoluciones registradas.`)} />}
      {dialogo === "renovar" && marcados.length > 0 && <RenovarEfectos efectos={marcados} onCerrar={() => setDialogo(null)} onHecho={(e) => { hecho(`Renovado por ${e.length === 1 ? e[0].nombre : `${e.length} efectos`}.`); abrir({ id: e[0].id }); }} />}
    </>
  );
}
