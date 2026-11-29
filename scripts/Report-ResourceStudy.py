"""Compare measured Windows process samples from two Actions artifacts."""
import argparse
import csv
import json
from pathlib import Path
from statistics import median

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt


METRICS = {
    "identificadores": "Identificadores abiertos",
    "gdi": "Objetos GDI",
    "user": "Objetos USER",
    "hilos": "Hilos",
    "ramMiB": "RAM (MiB)",
    "privadaMiB": "Memoria privada (MiB)",
    "cpuPctEquipo": "CPU del equipo (%)",
    "hijos": "Procesos secundarios observados",
}


def read_csv(file):
    with file.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def write_csv(file, rows):
    with file.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=rows[0])
        writer.writeheader()
        writer.writerows(rows)


def load(folder):
    checks = read_csv(folder / "pruebas-graficas.csv")
    if not any(c["prueba"] == "Cierre normal" and c["estado"] == "PASA" for c in checks):
        raise ValueError(f"Sin evidencia de cierre normal en {folder.name}")
    if any(c["estado"] == "FALLA" for c in checks):
        raise ValueError(f"Ensayo con fallos en {folder.name}")
    run = json.loads((folder / "ensayo.json").read_text(encoding="utf-8-sig"))
    series = read_csv(folder / "rendimiento.csv")
    time = [float(r["segundos"]) for r in series]
    if len(series) < 3 or min(b-a for a, b in zip(time, time[1:])) < 0 or time[-1] < run["segundosSolicitados"]:
        raise ValueError(f"Serie incompleta en {folder.name}")
    # Historical runs include a short burst in the final fraction of a second.
    # Keep one observation per second/phase so it cannot dominate endpoint medians.
    spaced = [series[0]]
    previous = time[0]
    for row, seconds in zip(series[1:], time[1:]):
        if seconds - previous < 1 and row.get("cpuPctEquipo"):
            row["cpuPctEquipo"] = ""
        if row["escenario"] != spaced[-1]["escenario"] or seconds - float(spaced[-1]["segundos"]) >= 1:
            spaced.append(row)
        previous = seconds
    types = read_csv(folder / "tipos-handles.csv")
    return spaced, types


def compare(base, candidate, output):
    data = {"Base": load(base), "Candidato": load(candidate)}
    summaries = []
    type_counts = []
    for label, (series, types) in data.items():
        for phase in dict.fromkeys(row["escenario"] for row in series):
            samples = [s for s in series if s["escenario"] == phase]
            for metric in METRICS:
                numbers = [float(s[metric]) for s in samples if s.get(metric)]
                if len(numbers) < 2:
                    continue
                # Non-overlapping windows of at most six measurements.
                n = min(6, len(numbers) // 2)
                early, late = median(numbers[:n]), median(numbers[-n:])
                summaries.append(dict(version=label, escenario=phase, metrica=metric,
                                      muestras=len(numbers), muestrasPorExtremo=n, medianaInicial=early,
                                      medianaFinal=late, diferencia=round(late-early, 4), maximo=max(numbers)))
            snapshots = {}
            for record in types:
                if record["escenario"] in (phase, phase + "-fin"):
                    snapshots.setdefault(int(record["segundos"]), {})[record["tipo"]] = int(record["cantidad"])
            if len(snapshots) < 2:
                continue
            first = snapshots[min(snapshots)]
            last = snapshots[max(snapshots)]
            for name in sorted(set(first) | set(last)):
                type_counts.append(dict(version=label, escenario=phase, tipo=name,
                                        primerSegundo=min(snapshots), ultimoSegundo=max(snapshots),
                                        inicial=first.get(name, 0), final=last.get(name, 0),
                                        diferencia=last.get(name, 0)-first.get(name, 0)))
    output.mkdir(parents=True, exist_ok=True)
    write_csv(output / "resumen-por-estado.csv", summaries)
    if not type_counts:
        raise ValueError("Faltan capturas comparables de los tipos de identificador.")
    write_csv(output / "cambio-por-tipo.csv", type_counts)

    fig, axes = plt.subplots(4, 2, figsize=(12, 11), sharex=True, layout="constrained")
    for axis, (metric, title) in zip(axes.flat, METRICS.items()):
        for label, color in (("Base", "#2265a3"), ("Candidato", "#a84216")):
            series = data[label][0]
            points = [(float(row["segundos"])/60, float(row[metric])) for row in series if row.get(metric)]
            if points:
                x, y = zip(*points)
                axis.plot(x, y, label=label, color=color, linewidth=1.3, alpha=.9)
        if not axis.lines:
            axis.text(.5, .5, "Sin medición", transform=axis.transAxes, ha="center")
        axis.set_title(title, loc="left", fontsize=11)
        axis.grid(alpha=.22)
    reference = data["Candidato"][0]
    phases = [(float(row["segundos"])/60, row["escenario"]) for i, row in enumerate(reference)
              if i == 0 or row["escenario"] != reference[i-1]["escenario"]]
    for index, (start, phase) in enumerate(phases):
        end = phases[index+1][0] if index+1 < len(phases) else float(reference[-1]["segundos"])/60
        for axis in axes.flat:
            if index % 2 == 0:
                axis.axvspan(start, end, color="#467392", alpha=.055, linewidth=0)
        axes[0, 0].text((start+end)/2, 1.012, str(index+1), fontsize=7, ha="center",
                        transform=axes[0, 0].get_xaxis_transform())
    for axis in axes[-1]:
        axis.set_xlabel("Minutos desde el inicio del ensayo")
    axes[0, 0].legend(loc="best")
    fig.suptitle("Guardian PC Pro · evolución medida en dos máquinas Windows", fontsize=15)
    legend = " · ".join(f"{i+1} {phase}" for i, (_, phase) in enumerate(phases))
    axes[-1, 0].set_xlabel("Minutos desde el inicio del ensayo")
    (output / "fases.txt").write_text(legend + "\n", encoding="utf-8")
    fig.savefig(output / "comparacion-recursos.png", dpi=150)
    plt.close(fig)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ("base", "candidato", "salida"):
        parser.add_argument(arg, type=Path)
    args = parser.parse_args()
    compare(args.base, args.candidato, args.salida)
