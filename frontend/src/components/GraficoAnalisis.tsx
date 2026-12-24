import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from "react";
import { abreviado, conSigno, escribir, marcasDeEje, variacion, type DatosGrafico, type Formato, type Punto } from "../lib/analisis";

interface Medida { nombre: string; formato: Formato; aditiva: boolean }
interface Props {
  datos: DatosGrafico;
  medida: Medida;
  /** «01/01/2026 – 24/12/2026» y el periodo con el que se compara. */
  periodos: { actual: string; anterior: string };
}

const ALTO = 220;
const MARGEN = { arriba: 22, abajo: 26, izquierda: 62, derecha: 8 };
/** Con más periodos que estos las columnas serían hilos: se dibuja una línea. */
const MAXIMO_COLUMNAS = 36;

/** Lo que mide el hueco del gráfico; en una prueba, que no mide nada, uno normal. */
function useAncho() {
  const ref = useRef<HTMLDivElement>(null);
  const [ancho, setAncho] = useState(760);
  useEffect(() => {
    const caja = ref.current;
    if (!caja) return;
    const medir = () => caja.clientWidth && setAncho(caja.clientWidth);
    medir();
    if (typeof ResizeObserver === "undefined") return;
    const vigia = new ResizeObserver(medir);
    vigia.observe(caja);
    return () => vigia.disconnect();
  }, []);
  return [ref, ancho] as const;
}

/** Una columna con las esquinas de su extremo redondeadas y recta en la base. */
function columna(x: number, ancho: number, base: number, punta: number): string {
  const r = Math.min(4, ancho / 2, Math.abs(punta - base));
  const s = punta <= base ? 1 : -1;
  return `M${x},${base}V${punta + s * r}Q${x},${punta} ${x + r},${punta}H${x + ancho - r}Q${x + ancho},${punta} ${x + ancho},${punta + s * r}V${base}Z`;
}

function Dato({ punto, medida, comparado, periodos }: { punto: Punto; medida: Medida; comparado: boolean; periodos: Props["periodos"] }) {
  const v = comparado ? variacion(punto.valor, punto.anterior, medida) : null;
  return (
    <>
      <span className="globo-titulo">{punto.nombre}</span>
      <span className="globo-dato"><i className="clave-actual" /><strong>{escribir(punto.valor, medida.formato)}</strong>{comparado ? periodos.actual : medida.nombre}</span>
      {comparado && <span className="globo-dato"><i className="clave-anterior" /><strong>{escribir(punto.anterior ?? 0, medida.formato)}</strong>{periodos.anterior}</span>}
      {v?.diferencia != null && <span className="globo-dato"><i /><strong>{conSigno(escribir(v.diferencia, medida.formato), v.diferencia)}</strong>{v.porcentaje != null && conSigno(escribir(v.porcentaje, "Porcentaje"), v.porcentaje)}</span>}
    </>
  );
}

/** La evolución de una medida, en columnas o en línea si son muchos periodos, con el anterior al lado si se compara. */
function Serie({ datos: { puntos, comparado }, medida, periodos }: Props) {
  const [caja, ancho] = useAncho();
  const [elegido, setElegido] = useState<number | null>(null);
  const valores = puntos.flatMap((p) => (comparado ? [p.valor, p.anterior ?? 0] : [p.valor]));
  const marcas = marcasDeEje(Math.min(...valores), Math.max(...valores));
  const [abajo, arriba] = [marcas[0], marcas[marcas.length - 1] || 1];
  const y = (v: number) => MARGEN.arriba + ((arriba - v) / (arriba - abajo || 1)) * (ALTO - MARGEN.arriba - MARGEN.abajo);
  const util = ancho - MARGEN.izquierda - MARGEN.derecha;
  const banda = util / puntos.length;
  const centro = (i: number) => MARGEN.izquierda + banda * (i + 0.5);
  const enLinea = puntos.length > MAXIMO_COLUMNAS;
  const grueso = Math.max(2, Math.min(24, comparado ? (banda * 0.7 - 2) / 2 : banda * 0.6));
  // Cada cuántos se escribe el nombre, para que no se pisen.
  const largo = Math.max(...puntos.map((p) => p.corto.length)) * 6.4 + 10;
  const cada = Math.max(1, Math.ceil(largo / banda));
  const mayor = puntos.reduce((m, p, i) => (p.valor > puntos[m].valor ? i : m), 0);
  const trazo = (de: (p: Punto) => number) => puntos.map((p, i) => `${i ? "L" : "M"}${centro(i).toFixed(1)},${y(de(p)).toFixed(1)}`).join("");

  const mover = (e: PointerEvent<SVGSVGElement>) => {
    const x = e.clientX - e.currentTarget.getBoundingClientRect().left - MARGEN.izquierda;
    setElegido(x < 0 || x > util ? null : Math.min(puntos.length - 1, Math.floor(x / banda)));
  };
  const teclear = (e: KeyboardEvent) => {
    const paso = e.key === "ArrowRight" ? 1 : e.key === "ArrowLeft" ? -1 : 0;
    if (e.key === "Escape") setElegido(null);
    if (!paso) return;
    e.preventDefault();
    setElegido((i) => Math.max(0, Math.min(puntos.length - 1, i === null ? (paso > 0 ? 0 : puntos.length - 1) : i + paso)));
  };

  return (
    <div className="lienzo-grafico" ref={caja}>
      <svg width={ancho} height={ALTO} role="img" tabIndex={0} aria-label={`${medida.nombre}: ${puntos.map((p) => `${p.nombre}, ${escribir(p.valor, medida.formato)}`).join("; ")}`}
        onPointerMove={mover} onPointerLeave={() => setElegido(null)} onKeyDown={teclear} onBlur={() => setElegido(null)}>
        {marcas.map((m) => (
          <g key={m}>
            <line className={m === 0 ? "eje" : "guia"} x1={MARGEN.izquierda} x2={ancho - MARGEN.derecha} y1={y(m)} y2={y(m)} />
            <text className="marca" x={MARGEN.izquierda - 8} y={y(m) + 4} textAnchor="end">{abreviado(m)}</text>
          </g>
        ))}
        {enLinea ? (
          <>
            {elegido !== null && <line className="cursor" x1={centro(elegido)} x2={centro(elegido)} y1={MARGEN.arriba} y2={ALTO - MARGEN.abajo} />}
            {comparado && <path className="linea-anterior" d={trazo((p) => p.anterior ?? 0)} />}
            <path className="linea-actual" d={trazo((p) => p.valor)} />
            {elegido !== null && <circle className="punto" cx={centro(elegido)} cy={y(puntos[elegido].valor)} r={5} />}
          </>
        ) : (
          <>
            {elegido !== null && <rect className="cursor-banda" x={centro(elegido) - banda / 2} y={MARGEN.arriba} width={banda} height={ALTO - MARGEN.arriba - MARGEN.abajo} />}
            {puntos.map((p, i) => (
              <g key={p.clave}>
                {comparado && !!p.anterior && <path className="barra-anterior" d={columna(centro(i) - grueso - 1, grueso, y(0), y(p.anterior))} />}
                {p.valor !== 0 && <path className="barra-actual" d={columna(comparado ? centro(i) + 1 : centro(i) - grueso / 2, grueso, y(0), y(p.valor))} />}
              </g>
            ))}
          </>
        )}
        {puntos[mayor].valor > 0 && <text className="valor-mayor" x={Math.max(MARGEN.izquierda + 20, Math.min(ancho - 40, centro(mayor) + (comparado && !enLinea ? grueso / 2 : 0)))} y={y(puntos[mayor].valor) - 6} textAnchor="middle">{escribir(puntos[mayor].valor, medida.formato)}</text>}
        {puntos.map((p, i) => i % cada === 0 && <text key={p.clave} className="marca" x={centro(i)} y={ALTO - 8} textAnchor="middle">{p.corto}</text>)}
      </svg>
      {elegido !== null && (
        <div className="globo-grafico" role="status" style={centro(elegido) > ancho / 2 ? { right: ancho - centro(elegido) + 14 } : { left: centro(elegido) + 14 }}>
          <Dato punto={puntos[elegido]} medida={medida} comparado={comparado} periodos={periodos} />
        </div>
      )}
    </div>
  );
}

/** Los mayores grupos, en barras; o lo que ha subido y bajado cada uno, a los dos lados del cero. */
function Barras({ datos: { tipo, puntos, comparado }, medida, periodos }: Props) {
  const [elegido, setElegido] = useState<string | null>(null);
  const deDiferencias = tipo === "variacion";
  const de = (p: Punto) => (deDiferencias ? p.valor - (p.anterior ?? 0) : p.valor);
  const valores = puntos.flatMap((p) => (comparado && !deDiferencias ? [p.valor, p.anterior ?? 0] : [de(p)]));
  const [abajo, arriba] = [Math.min(0, ...valores), Math.max(0, ...valores)];
  const total = arriba - abajo || 1;
  const cero = (-abajo / total) * 100;
  const barra = (v: number) => ({ left: `${v < 0 ? cero - (-v / total) * 100 : cero}%`, width: `${(Math.abs(v) / total) * 100}%` });
  return (
    <ul className={abajo < 0 ? "barras-grafico con-negativos" : "barras-grafico"} aria-label={medida.nombre}>
      {puntos.map((p) => {
        const v = de(p);
        return (
          <li key={p.clave || p.nombre} tabIndex={0} onPointerEnter={() => setElegido(p.clave)} onPointerLeave={() => setElegido(null)} onFocus={() => setElegido(p.clave)} onBlur={() => setElegido(null)}>
            <span className="barra-nombre" title={p.nombre}>{p.nombre}</span>
            <span className="barra-hueco">
              {abajo < 0 && <i className="barra-cero" style={{ left: `${cero}%` }} />}
              {v !== 0 && <i className={`barra ${deDiferencias ? (v < 0 ? "baja" : "sube") : "actual"}${v < 0 ? " negativa" : ""}`} style={barra(v)} />}
              {comparado && !deDiferencias && !!p.anterior && <i className={`barra anterior${(p.anterior ?? 0) < 0 ? " negativa" : ""}`} style={barra(p.anterior ?? 0)} />}
            </span>
            <span className="barra-valor">{deDiferencias ? conSigno(escribir(v, medida.formato), v) : escribir(v, medida.formato)}</span>
            {elegido === p.clave && comparado && <span className="globo-grafico" role="status"><Dato punto={p} medida={medida} comparado periodos={periodos} /></span>}
          </li>
        );
      })}
    </ul>
  );
}

/** El gráfico de una medida del informe. La tabla que lleva debajo tiene todos sus datos. */
export function GraficoAnalisis(props: Props) {
  const { datos, medida, periodos } = props;
  const titulo = datos.tipo === "variacion" ? `Variación de ${medida.nombre.charAt(0).toLowerCase()}${medida.nombre.slice(1)}` : medida.nombre;
  const primeros = datos.tipo !== "serie" && datos.deCuantos > datos.puntos.length;
  return (
    <figure className="grafico-analisis">
      <figcaption>
        <strong>{titulo}</strong>
        {primeros && <span>{`${datos.puntos.length} principales de ${escribir(datos.deCuantos, "Entero")}`}</span>}
        {datos.comparado && datos.tipo !== "variacion" && (
          <span className="leyenda-grafico"><span><i className="clave-actual" />{periodos.actual}</span><span><i className="clave-anterior" />{periodos.anterior}</span></span>
        )}
      </figcaption>
      {datos.tipo === "serie" ? <Serie {...props} /> : <Barras {...props} />}
    </figure>
  );
}
