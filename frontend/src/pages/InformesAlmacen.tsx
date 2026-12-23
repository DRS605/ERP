import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { Cifra } from "../components/Cifra";
import { DataTable, type Columna } from "../components/DataTable";
import { EnlaceLote } from "../components/EnlaceLote";
import { leerAlmacenes, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { nombreMetodo } from "../lib/existencias";
import type { Familia } from "../lib/familias";
import { cantidad, eur, eurPrecio, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import {
  COLUMNAS_MOVIDO, DETALLES_VALORACION, DIAS_MINIMOS, entradoYSalido, esteAnio, PARADOS, type DetalleValoracion, type Movido, type MovimientosDePeriodo, type RenglonMovimientos, type RenglonRotacion,
  type RenglonValoracion, type RotacionAlmacen, type ValoracionAlmacen,
} from "../lib/informesAlmacen";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen } from "../lib/movimientosStock";
import { redondear } from "../lib/redondeo";
import { useAnotarConsulta, useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

/** Los artículos sin familia. */
const SIN_FAMILIA = "00000000-0000-0000-0000-000000000000";
interface FiltrosComunes { texto: string; almacenId: string; familiaId: string }
const comunesDe = (q: URLSearchParams): FiltrosComunes => ({ texto: q.get("texto") ?? "", almacenId: q.get("almacenId") ?? "", familiaId: q.get("familiaId") ?? "" });

/** Lee un informe cada vez que cambia lo elegido; al escribir espera a que se pare. Mientras llega el nuevo se sigue viendo el de antes. */
function useInforme<T>(ruta: string, consulta: string, escribiendo: boolean) {
  const [informe, setInforme] = useState<T | null>(null);
  const [error, setError] = useState("");
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<T>(`${ruta}${consulta}`)
      .then((i) => { if (vigente) { setInforme(i); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [ruta, consulta]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, escribiendo ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  return { informe, error };
}

/** Título, impresos y filtros, iguales en los tres informes. */
function Informe<F extends FiltrosComunes>({ titulo, ruta, archivo, consulta, consultaPdf, filtros, onFiltros, antes, error, cargando, children, mas }: {
  titulo: string; ruta: string; archivo: string; consulta: string; consultaPdf?: string; filtros: F; onFiltros: (cambio: Partial<FiltrosComunes>) => void; antes?: ReactNode; mas: ReactNode; error: string; cargando: boolean; children: ReactNode;
}) {
  const toast = useToast();
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  useEffect(() => {
    void leerAlmacenes().then(setAlmacenes);
    api.get<Familia[]>("/familias").then((l) => setFamilias(Array.isArray(l) ? l : [])).catch(() => setFamilias([]));
  }, []);
  const descargar = (formato: "pdf" | "csv") => descargarListado(`${ruta}/lista.${formato}${formato === "pdf" ? consultaPdf ?? consulta : consulta}`, `${archivo}.${formato}`).catch((e: Error) => toast(e.message, "err"));

  return (
    <div>
      <div className="cabecera-lista">
        <h1>{titulo}</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" onClick={() => void descargar("pdf")}>PDF</button>
        </div>
      </div>
      {antes && <div className="acciones-lista filtros-lista">{antes}</div>}
      <div className="acciones-lista filtros-lista">
        <input className="buscador" type="search" aria-label="Buscar artículo" placeholder="Buscar" value={filtros.texto} onChange={(e) => onFiltros({ texto: e.target.value })} />
        {almacenes.length > 1 && (
          <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => onFiltros({ almacenId: e.target.value })}>
            <option value="">Todos los almacenes</option>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
          </select>
        )}
        {familias.length > 0 && (
          <select aria-label="Familia" value={filtros.familiaId} onChange={(e) => onFiltros({ familiaId: e.target.value })}>
            <option value="">Todas las familias</option>
            {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            <option value={SIN_FAMILIA}>Sin familia</option>
          </select>
        )}
        {mas}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {cargando ? !error && <p className="muted">Cargando…</p> : children}
    </div>
  );
}

/** Desde y hasta, sin pasar de hoy. */
function Periodo({ desde, hasta, onCambio }: { desde: string; hasta: string; onCambio: (cambio: { desde?: string; hasta?: string }) => void }) {
  return (
    <>
      <label className="entre-fechas">Desde <input type="date" max={hasta || hoyIso()} value={desde} onChange={(e) => onCambio({ desde: e.target.value })} /></label>
      <label className="entre-fechas">Hasta <input type="date" max={hoyIso()} value={hasta} onChange={(e) => onCambio({ hasta: e.target.value })} /></label>
    </>
  );
}

const conCodigo = (nombre: string, codigo: string | null) => <><strong>{nombre}</strong>{codigo && <span className="dato-menor mono">{codigo}</span>}</>;
const enColor = (n: number, texto: string) => (n < 0 ? <span className="neg">{texto}</span> : texto);
const cuantos = (n: number, uno: string, varios: string) => `${n} ${n === 1 ? uno : varios}`;

/** Lo que valen las existencias ahora o al acabar un día: por artículo, por almacén, por ubicación y lote o por familia. */
export function ValoracionExistencias() {
  const ir = useIr();
  const pedido = useConsulta();
  const [filtros, setFiltros] = useState(() => ({ ...comunesDe(pedido), fecha: pedido.get("fecha") ?? "", detalle: DETALLES_VALORACION.find(([d]) => d === pedido.get("detalle"))?.[0] ?? ("Articulo" as DetalleValoracion) }));
  const consulta = consultaDe(filtros);
  useAnotarConsulta(consultaDe({ ...filtros, detalle: filtros.detalle === "Articulo" ? "" : filtros.detalle }));
  const { informe, error } = useInforme<ValoracionAlmacen>("/inventario/informes/valoracion", consulta, !!filtros.texto);
  // Mientras llega el otro detalle se sigue viendo el de antes, con sus columnas.
  const detalle = informe?.detalle ?? "Articulo";
  const filas = useMemo(() => informe?.filas ?? [], [informe]);

  const columnas = useMemo<Columna<RenglonValoracion>[]>(() => {
    const [porSitio, porGrupo] = [detalle === "Sitio", detalle === "Familia" || detalle === "Almacen"];
    if (porGrupo) {
      return [
        { clave: "nombre", titulo: detalle === "Familia" ? "Familia" : "Almacén", minimo: 200, valor: (f) => f.nombre, render: (f) => <strong>{f.nombre}</strong> },
        { clave: "articulos", titulo: "Artículos", numerica: true, valor: (f) => f.articulos, render: (f) => cantidad(f.articulos) },
        { clave: "valor", titulo: "Valor", numerica: true, valor: (f) => f.valor, render: (f) => <strong>{eur(f.valor)}</strong>, suma: (t) => eur(t) },
        { clave: "porcentaje", titulo: "Del total", numerica: true, valor: (f) => f.porcentaje, render: (f) => `${cantidad(f.porcentaje)} %` },
      ];
    }

    return [
      { clave: "nombre", titulo: "Artículo", minimo: 180, valor: (f) => f.nombre, render: (f) => conCodigo(f.nombre, f.codigo) },
      { clave: "codigo", titulo: "Código", soloExportar: true, render: (f) => f.codigo },
      { clave: "familia", titulo: "Familia", soloExportar: porSitio, render: (f) => f.familia },
      ...(detalle === "Articulo" ? [] : [{ clave: "almacen", titulo: "Almacén", filtro: "opciones" as const, render: (f: RenglonValoracion) => f.almacen }]),
      ...(porSitio ? [
        { clave: "ubicacion", titulo: "Ubicación", render: (f: RenglonValoracion) => <span className="mono">{f.ubicacion}</span> },
        { clave: "lote", titulo: "Lote", valor: (f: RenglonValoracion) => f.lote ?? "", render: (f: RenglonValoracion) => <EnlaceLote codigo={f.lote} loteId={f.loteId} /> },
        { clave: "caducidad", titulo: "Caducidad", valor: (f: RenglonValoracion) => f.caducidad ?? "", render: (f: RenglonValoracion) => f.caducidad && fecha(f.caducidad) },
        { clave: "costeLote", titulo: "Entró a", numerica: true, valor: (f: RenglonValoracion) => f.costeLote, render: (f: RenglonValoracion) => f.costeLote !== null && eurPrecio(f.costeLote) },
      ] : []),
      { clave: "cantidad", titulo: "Hay", numerica: true, valor: (f) => f.cantidad, render: (f) => f.cantidad !== null && <span className={f.cantidad < 0 ? "neg entero" : "entero"}>{cantidadCon(f.cantidad, f.unidad)}</span> },
      { clave: "coste", titulo: "Coste", numerica: true, valor: (f) => f.coste, render: (f) => (f.coste ? eurPrecio(f.coste) : <span className="pill warn">Sin coste</span>) },
      { clave: "valor", titulo: "Valor", numerica: true, valor: (f) => f.valor, render: (f) => <strong>{eur(f.valor)}</strong>, suma: (t) => eur(t) },
      { clave: "porcentaje", titulo: "Del total", numerica: true, valor: (f) => f.porcentaje, render: (f) => `${cantidad(f.porcentaje)} %` },
    ];
  }, [detalle]);

  return (
    <Informe titulo="Valoración de existencias" ruta="/inventario/informes/valoracion" archivo="valoracion-existencias" consulta={consulta} filtros={filtros} onFiltros={(c) => setFiltros((f) => ({ ...f, ...c }))}
      error={error} cargando={informe === null}
      antes={(
        <div className="segmentado" role="group" aria-label="Cómo se reparte">
          {DETALLES_VALORACION.map(([valor, nombre]) => (
            <button key={valor} type="button" className={filtros.detalle === valor ? "activo" : ""} aria-pressed={filtros.detalle === valor} onClick={() => setFiltros((f) => ({ ...f, detalle: valor }))}>{nombre}</button>
          ))}
        </div>
      )}
      mas={<label className="entre-fechas">Al acabar el día <input type="date" max={hoyIso()} value={filtros.fecha || hoyIso()} onChange={(e) => setFiltros((f) => ({ ...f, fecha: e.target.value === hoyIso() ? "" : e.target.value }))} /></label>}>
      {informe && (
        <>
          <div className="cifras-riesgo cifras-cuatro" aria-label="Cifras de la valoración">
            <Cifra titulo="Valor" valor={eur(informe.valor)} detalle={`Por ${nombreMetodo(informe.metodo)}, a ${fecha(informe.fecha)}`} />
            <Cifra titulo="Artículos" valor={cantidad(informe.articulos)} />
            <Cifra titulo="Sin coste" valor={cantidad(informe.sinCoste)} tono={informe.sinCoste > 0 ? "warn" : undefined} detalle={informe.sinCoste > 0 ? "Cuentan como si no valieran nada" : undefined} />
            <Cifra titulo="En negativo" valor={cantidad(informe.negativos)} tono={informe.negativos > 0 ? "neg" : undefined} detalle={informe.negativos > 0 ? "No se valoran" : undefined} />
          </div>
          {informe.negativos > 0 && ir && !filtros.fecha && (
            <p className="nota-campo nota-informe"><button type="button" className="enlace" onClick={() => ir(`/stock?vista=Sitio&cuales=Negativas${filtros.almacenId && `&almacenId=${filtros.almacenId}`}`)}>Ver lo que está en negativo</button></p>
          )}
          <div className="tarjeta-lista">
            <DataTable key={detalle} nombres={detalle === "Familia" ? ["familia", "familias"] : detalle === "Almacen" ? ["almacén", "almacenes"] : detalle === "Articulo" ? ["artículo", "artículos"] : ["línea", "líneas"]}
              exportarComo="valoracion-existencias" columnas={columnas} filas={filas} claveFila={(f) => `${f.productoId ?? f.nombre}|${f.almacen ?? ""}|${f.ubicacion ?? ""}|${f.lote ?? ""}`}
              onFila={ir && detalle !== "Familia" && detalle !== "Almacen" ? (f) => ir(`/productos/${f.productoId}?pestana=kardex`) : undefined} vacio="No había existencias de lo elegido." />
          </div>
        </>
      )}
    </Informe>
  );
}

/** Lo que había, lo que ha entrado y salido por cada motivo y lo que queda de cada artículo en un periodo. */
export function EntradasSalidasPeriodo() {
  const ir = useIr();
  const pedido = useConsulta();
  const [filtros, setFiltros] = useState(() => ({ ...comunesDe(pedido), desde: pedido.get("desde") ?? esteAnio().desde, hasta: pedido.get("hasta") ?? esteAnio().hasta, porFamilia: pedido.get("porFamilia") ?? "", enEuros: pedido.get("enEuros") ?? "" }));
  const { enEuros, ...elegidos } = filtros;
  const consulta = consultaDe(elegidos);
  useAnotarConsulta(consultaDe(filtros));
  const { informe, error } = useInforme<MovimientosDePeriodo>("/inventario/informes/movimientos", consulta, !!filtros.texto);
  const filas = useMemo(() => informe?.filas ?? [], [informe]);
  const deFamilias = filas.length > 0 && filas[0].productoId === null;
  // De una familia no se pueden sumar kilos con cajas: solo los importes.
  const euros = enEuros === "true" || deFamilias;

  const columnas = useMemo<Columna<RenglonMovimientos>[]>(() => {
    const lo = (m: Movido) => (euros ? m.importe : m.cantidad);
    const escrito = (n: number) => (euros ? eur(n) : cantidad(n));
    const sumado = euros ? { suma: (t: number) => eur(t) } : {};
    const movido = (clave: keyof RenglonMovimientos & string, titulo: string, de: (r: RenglonMovimientos) => number, siempre = false): Columna<RenglonMovimientos> =>
      ({ clave, titulo, numerica: true, valor: de, render: (r) => (siempre || de(r) !== 0) && enColor(de(r), escrito(de(r))), ...sumado });
    return [
      { clave: "nombre", titulo: deFamilias ? "Familia" : "Artículo", minimo: 180, valor: (r) => r.nombre, render: (r) => conCodigo(r.nombre, r.codigo) },
      { clave: "codigo", titulo: "Código", soloExportar: true, render: (r) => r.codigo },
      { clave: "familia", titulo: "Familia", soloExportar: true, render: (r) => r.familia },
      { clave: "unidad", titulo: "Unidad", soloExportar: true, render: (r) => r.unidad },
      movido("inicial", "Había", (r) => lo(r.inicial), true),
      // Lo que nadie ha movido no ocupa una columna.
      ...COLUMNAS_MOVIDO.filter(([clave]) => filas.some((r) => lo(r[clave]) !== 0)).map(([clave, titulo]) => movido(clave, titulo, (r) => lo(r[clave]))),
      ...(euros && filas.some((r) => r.cambioDeValor !== 0) ? [movido("cambioDeValor", "Cambio de valor", (r) => r.cambioDeValor)] : []),
      { ...movido("final", "Queda", (r) => lo(r.final), true), render: (r) => <strong className={lo(r.final) < 0 ? "neg entero" : "entero"}>{euros ? eur(r.final.importe) : cantidadCon(r.final.cantidad, r.unidad)}</strong> },
    ];
  }, [filas, euros, deFamilias]);

  const total = informe && entradoYSalido(informe.total);
  return (
    <Informe titulo="Entradas y salidas por periodo" ruta="/inventario/informes/movimientos" archivo="entradas-y-salidas" consulta={consulta} consultaPdf={consultaDe(filtros)} filtros={filtros}
      onFiltros={(c) => setFiltros((f) => ({ ...f, ...c }))} error={error} cargando={informe === null}
      antes={(
        <>
          <div className="segmentado" role="group" aria-label="Agrupado">
            {([["", "Por artículo"], ["true", "Por familia"]] as const).map(([valor, nombre]) => (
              <button key={nombre} type="button" className={filtros.porFamilia === valor ? "activo" : ""} aria-pressed={filtros.porFamilia === valor} onClick={() => setFiltros((f) => ({ ...f, porFamilia: valor }))}>{nombre}</button>
            ))}
          </div>
          {!filtros.porFamilia && (
            <div className="segmentado" role="group" aria-label="Medido en">
              {([["", "Cantidad"], ["true", "Euros"]] as const).map(([valor, nombre]) => (
                <button key={nombre} type="button" className={enEuros === valor ? "activo" : ""} aria-pressed={enEuros === valor} onClick={() => setFiltros((f) => ({ ...f, enEuros: valor }))}>{nombre}</button>
              ))}
            </div>
          )}
        </>
      )}
      mas={<Periodo desde={filtros.desde} hasta={filtros.hasta} onCambio={(c) => setFiltros((f) => ({ ...f, ...c }))} />}>
      {informe && total && (
        <>
          <div className="cifras-riesgo cifras-cuatro" aria-label="Cifras del periodo">
            <Cifra titulo="Valía" valor={eur(informe.total.inicial.importe)} detalle={`Antes del ${fecha(informe.desde)}`} />
            <Cifra titulo="Ha entrado" valor={eur(total.entradas)} />
            <Cifra titulo="Ha salido" valor={eur(total.salidas)} detalle={informe.total.cambioDeValor !== 0 ? `Cambio de valor: ${eur(informe.total.cambioDeValor)}` : undefined} />
            <Cifra titulo="Vale" valor={eur(informe.total.final.importe)} detalle={`Al acabar el ${fecha(informe.hasta)}`} />
          </div>
          <div className="tarjeta-lista">
            <DataTable key={`${deFamilias}${euros}`} nombres={deFamilias ? ["familia", "familias"] : ["artículo", "artículos"]} exportarComo="entradas-y-salidas" columnas={columnas} filas={filas} claveFila={(r) => r.productoId ?? r.nombre}
              onFila={ir && !deFamilias ? (r) => ir(`/productos/${r.productoId}?${new URLSearchParams({ pestana: "kardex", desde: informe.desde, hasta: informe.hasta })}`) : undefined} vacio="Nada había ni se ha movido de lo elegido." />
          </div>
        </>
      )}
    </Informe>
  );
}

/** Cuántas veces al año se renueva cada artículo, para cuántos días hay y cuánto lleva parado. */
export function RotacionExistencias() {
  const ir = useIr();
  const pedido = useConsulta();
  const [filtros, setFiltros] = useState(() => ({ ...comunesDe(pedido), desde: pedido.get("desde") ?? esteAnio().desde, hasta: pedido.get("hasta") ?? esteAnio().hasta, paradosDias: PARADOS.find(([d]) => d === pedido.get("paradosDias"))?.[0] ?? "" }));
  const consulta = consultaDe(filtros);
  useAnotarConsulta(consulta);
  const { informe, error } = useInforme<RotacionAlmacen>("/inventario/informes/rotacion", consulta, !!filtros.texto);
  const filas = useMemo(() => informe?.filas ?? [], [informe]);

  const columnas = useMemo<Columna<RenglonRotacion>[]>(() => [
    { clave: "articulo", titulo: "Artículo", minimo: 180, valor: (r) => r.articulo, render: (r) => conCodigo(r.articulo, r.codigo) },
    { clave: "codigo", titulo: "Código", soloExportar: true, render: (r) => r.codigo },
    { clave: "familia", titulo: "Familia", soloExportar: true, render: (r) => r.familia },
    { clave: "hay", titulo: "Hay", numerica: true, valor: (r) => r.hay, render: (r) => <span className={r.hay < 0 ? "neg entero" : "entero"}>{cantidadCon(r.hay, r.unidad)}</span> },
    { clave: "valor", titulo: "Valor", numerica: true, valor: (r) => r.valor, render: (r) => eur(r.valor), suma: (t) => eur(t) },
    { clave: "medio", titulo: "De media", numerica: true, valor: (r) => r.medio, render: (r) => cantidad(redondear(r.medio)) },
    { clave: "salidas", titulo: "Ha salido", numerica: true, valor: (r) => r.salidas, render: (r) => r.salidas !== 0 && cantidad(r.salidas) },
    { clave: "rotacion", titulo: "Veces al año", numerica: true, valor: (r) => r.rotacion, render: (r) => (r.rotacion !== null ? <strong>{cantidad(r.rotacion)}</strong> : r.dias < DIAS_MINIMOS && <span className="entero">{cuantos(r.dias, "día contado", "días contados")}</span>) },
    { clave: "cobertura", titulo: "Queda para", numerica: true, valor: (r) => r.cobertura, render: (r) => r.cobertura !== null && <span className="entero">{cuantos(Math.round(r.cobertura), "día", "días")}</span> },
    { clave: "ultimaEntrada", titulo: "Última entrada", valor: (r) => r.ultimaEntrada ?? "", render: (r) => r.ultimaEntrada && fecha(r.ultimaEntrada) },
    { clave: "ultimaSalida", titulo: "Última salida", valor: (r) => r.ultimaSalida ?? "", render: (r) => r.ultimaSalida && fecha(r.ultimaSalida) },
    { clave: "diasParado", titulo: "Parado", numerica: true, valor: (r) => r.diasParado, render: (r) => !!r.diasParado && r.hay > 0 && <span className={r.diasParado > 180 ? "pill err" : r.diasParado > 90 ? "pill warn" : "entero"}>{cuantos(r.diasParado, "día", "días")}</span> },
  ], []);

  return (
    <Informe titulo="Rotación de existencias" ruta="/inventario/informes/rotacion" archivo="rotacion" consulta={consulta} filtros={filtros} onFiltros={(c) => setFiltros((f) => ({ ...f, ...c }))} error={error} cargando={informe === null}
      mas={(
        <>
          <select aria-label="Parados" value={filtros.paradosDias} onChange={(e) => setFiltros((f) => ({ ...f, paradosDias: e.target.value }))}>
            <option value="">Se muevan o no</option>
            {PARADOS.map(([dias, nombre]) => <option key={dias} value={dias}>{nombre}</option>)}
          </select>
          <Periodo desde={filtros.desde} hasta={filtros.hasta} onCambio={(c) => setFiltros((f) => ({ ...f, ...c }))} />
        </>
      )}>
      {informe && (
        <>
          <div className="cifras-riesgo cifras-cuatro" aria-label="Cifras de la rotación">
            <Cifra titulo="Rotación" valor={informe.rotacion === null ? (filas.length > 0 ? "Pocos días" : "Sin existencias") : `${cantidad(informe.rotacion)} ${informe.rotacion === 1 ? "vez" : "veces"} al año`} detalle={`Del ${fecha(informe.desde)} al ${fecha(informe.hasta)}`} />
            <Cifra titulo="Ha salido" valor={eur(informe.costeSalidas)} detalle="Vendido, consumido o gastado al fabricar" />
            <Cifra titulo="Valor medio" valor={eur(informe.valorMedio)} detalle={`Ahora: ${eur(informe.valor)}`} />
            <Cifra titulo="Sin ninguna salida" valor={eur(informe.sinSalidas)} tono={informe.sinSalidas > 0 ? "warn" : undefined} detalle="Lo que vale lo que no se ha movido" />
          </div>
          <div className="tarjeta-lista">
            <DataTable nombres={["artículo", "artículos"]} exportarComo="rotacion" columnas={columnas} filas={filas} claveFila={(r) => r.productoId} onFila={ir && ((r) => ir(`/productos/${r.productoId}?pestana=kardex`))}
              vacio={filtros.paradosDias ? "Nada lleva tanto tiempo parado." : "Nada había ni se ha movido de lo elegido."} />
          </div>
        </>
      )}
    </Informe>
  );
}
