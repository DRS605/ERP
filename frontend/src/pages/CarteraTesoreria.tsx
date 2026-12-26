import { useCallback, useEffect, useMemo, useState } from "react";
import { CompensarFactura } from "../components/CompensarFactura";
import { FichaEnPagina } from "../components/Ficha";
import { ListaDeOperaciones, useOperaciones } from "../components/ListaDeOperaciones";
import { marcarFilas } from "../components/MarcaFilas";
import { TablaCartera } from "../components/TablaCartera";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { prepararEfecto } from "../lib/efectos";
import { eur } from "../lib/format";
import { esEuro } from "../lib/moneda";
import { claveLinea, consulta as loVe, estaLibre, gestiona, rutaDeRemesa, type Cartera, type LineaCartera, type SentidoCartera } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";
import { claveVencimiento, prepararRemesa } from "../lib/remesas";
import { prepararRemesaPago } from "../lib/remesasPago";
import { RutaFicha, useAnotarConsulta, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { FichaOperacion } from "./FichaOperacion";
import { NuevaOperacion } from "./NuevaOperacion";

/** Los cobros o los pagos: los vencimientos pendientes, de los que se seleccionan los que se saldan juntos, y los ya registrados. */
export function CarteraTesoreria({ sentido }: { sentido: SentidoCartera }) {
  const compra = sentido === "Pago";
  const toast = useToast();
  const inicial = useConsulta();
  const [ver, setVer] = useState<"pendientes" | "registrados">(inicial.get("ver") === "registrados" ? "registrados" : "pendientes");
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [texto, setTexto] = useState("");
  const [hasta, setHasta] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  // Con lo que se abre uno nuevo: lo seleccionado, o la línea que se pulsa.
  const [nuevas, setNuevas] = useState<LineaCartera[]>([]);
  const [compensar, setCompensar] = useState<LineaCartera | null>(null);
  const [puede, ve] = [gestiona(sentido), loVe(sentido)];
  const base = compra ? "/pagos" : "/cobros";
  const nombres: [string, string] = compra ? ["pago", "pagos"] : ["cobro", "cobros"];

  const consulta = consultaDe({ sentido, texto: texto.trim(), hasta });
  const cargar = useCallback(() => {
    if (!ve) return undefined;
    let vigente = true;
    api.get<Cartera>(`/tesoreria/cartera${consulta}`).then((c) => { if (vigente) { setCartera(c?.lineas ? c : null); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta, ve]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const registrados = useOperaciones(ve && ver === "registrados", sentido);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(registrados.operaciones, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  useAnotarConsulta(!ficha && ver === "registrados" ? "?ver=registrados" : "");

  const lineas = useMemo(() => cartera?.lineas ?? [], [cartera]);
  const marcar = useCallback((claves: string[], marcado: boolean) => setElegidos((e) => marcarFilas(e, claves, marcado)), []);
  const marcadas = useMemo(() => lineas.filter((l) => elegidos.has(claveLinea(l))), [lineas, elegidos]);
  const suma = redondear(marcadas.reduce((t, l) => t + l.pendiente, 0));
  const unSaldo = marcadas.length === 1 && marcadas[0].pendiente < 0 && marcadas[0].tipo !== "CarteraInicial" ? marcadas[0] : null;
  const ir = useIr();
  // En una remesa van los vencimientos en euros que no estén ya en otra. En las de pagos, también los abonos que se descuentan.
  const remesables = !ir ? [] : marcadas.filter((l) => estaLibre(l) && esEuro(l.divisa) && (compra ? l.tipo !== "Factura" : l.tipo !== "Gasto" && l.pendiente > 0));
  const sePuedeRemesar = suma > 0 && remesables.length > 0 && remesables.length === marcadas.length;
  const remesar = () => { (compra ? prepararRemesaPago : prepararRemesa)(remesables.map((l) => claveVencimiento({ ...l, numero: l.vencimiento ?? 1 }))); ir?.(rutaDeRemesa(sentido, "nuevo")); };
  // Los efectos son de un solo cliente o proveedor, y en euros.
  const documentables = !!ir && suma > 0 && marcadas.every((l) => estaLibre(l) && esEuro(l.divisa)) && new Set(marcadas.map((l) => l.terceroId ?? l.tercero)).size === 1;
  const documentar = () => { prepararEfecto(sentido, marcadas); ir?.(`/efectos/nuevo?sentido=${sentido}`); };
  const empezar = (con: LineaCartera[]) => { setNuevas(con); abrir(null); };
  const cambiado = () => { cargar(); registrados.cargar(); };

  if (!ve) return <div><h1>{compra ? "Pagos" : "Cobros"}</h1><p className="aviso" role="note">No tienes permiso para consultar los {nombres[1]}.</p></div>;
  return (
    <>
      <RutaFicha base={base} {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(registrados.tabla.visibles)}>
          <FichaOperacion key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cambiado} />
        </FichaEnPagina>
      ) : ficha && puede ? (
        <FichaEnPagina>
          <NuevaOperacion key={ficha.apertura} sentido={sentido} lineas={nuevas} onCerrar={() => { setNuevas([]); cerrar(); }}
            onHecho={(o) => { toast(`${o.numero} registrado: ${eur(Math.abs(o.importe))}.`, "ok"); setNuevas([]); setElegidos(new Set()); cambiado(); abrir({ id: o.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>{compra ? "Pagos" : "Cobros"}</h1>
            <div className="acciones-lista">
              <div className="segmentado" role="group" aria-label="Mostrar">
                <button type="button" className={ver === "pendientes" ? "activo" : ""} aria-pressed={ver === "pendientes"} onClick={() => setVer("pendientes")}>Pendientes</button>
                <button type="button" className={ver === "registrados" ? "activo" : ""} aria-pressed={ver === "registrados"} onClick={() => setVer("registrados")}>Registrados</button>
              </div>
              {puede && <button type="button" className="btn small" onClick={() => empezar([])}>+ Nuevo {nombres[0]}</button>}
            </div>
          </div>
          {ver === "registrados" ? <ListaDeOperaciones operaciones={registrados} nombres={nombres} exportarComo={nombres[1]} onAbrir={(o) => abrir({ id: o.id })} /> : (
            <>
              <div className="acciones-lista filtros-lista">
                <input className="buscador" type="search" aria-label="Buscar vencimientos" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
                <label className="entre-fechas">Vencimiento hasta <input type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></label>
                {cartera && (
                  <>
                    <span className="pill">Pendiente: {eur(cartera.pendiente)}</span>
                    {cartera.vencido > 0 && <span className="pill err">Vencido: {eur(cartera.vencido)}</span>}
                    {cartera.aFavor > 0 && <span className="pill info">{compra ? "A favor de la empresa" : "A favor de clientes"}: {eur(cartera.aFavor)}</span>}
                  </>
                )}
              </div>
              {marcadas.length > 0 && (
                <div className="barra-elegidos" role="toolbar" aria-label="Con los vencimientos seleccionados">
                  <strong>{marcadas.length} {marcadas.length === 1 ? "seleccionado" : "seleccionados"} · {eur(suma)}</strong>
                  <button type="button" className="btn small" onClick={() => empezar(marcadas)}>{suma < 0 ? (compra ? "Registrar reembolso" : "Registrar devolución") : `Registrar ${nombres[0]}`}</button>
                  {sePuedeRemesar && <button type="button" className="btn small secondary" onClick={remesar}>Incluir en una remesa</button>}
                  {documentables && <button type="button" className="btn small secondary" onClick={documentar}>Registrar pagaré o cheque</button>}
                  {unSaldo && <button type="button" className="btn small secondary" onClick={() => setCompensar(unSaldo)}>Compensar con otra factura</button>}
                  <button type="button" className="btn small ghost" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
                </div>
              )}
              {error && <p className="aviso error" role="alert">{error}</p>}
              {cartera === null && !error && <p className="muted">Cargando…</p>}
              {cartera?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
              {cartera && (
                <TablaCartera sentido={sentido} lineas={lineas} elegidos={elegidos} onMarcar={puede ? marcar : undefined} exportarComo={`${nombres[1]}-pendientes`}
                  onFila={!puede ? undefined : (l) => (l.efecto ? ir?.(`/efectos/${l.efecto.id}`) : l.remesa === null ? empezar([l]) : l.remesaId && ir ? ir(rutaDeRemesa(sentido, l.remesaId)) : toast(`${l.numero} está en la remesa ${l.remesa}.`))} />
              )}
            </>
          )}
        </div>
      )}
      {compensar && (
        <CompensarFactura compra={compra} factura={{ id: compensar.documentoId, numeroCompleto: compensar.numero }} onCerrar={() => setCompensar(null)}
          onHecho={() => { setCompensar(null); setElegidos(new Set()); cargar(); }} />
      )}
    </>
  );
}
