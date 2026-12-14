# Sensor Gateway API

The gateway exposes readings over HTTP. This page was exported from a wiki.

## Endpoints

### `GET /v1/readings`

Returns the latest reading for each sensor.

```http
GET /v1/readings?site=B HTTP/1.1
Accept: application/json
```

```json
{
  "sensor": "RH-07",
  "relativeHumidity": 81.5,
  "takenAt": "2026-03-02T09:14:00Z"
}
```

### `POST /v1/calibrations`

<details>
<summary>Inline HTML from the wiki export</summary>
<p>This block is raw HTML. A publisher must not run it, and must not lose it.</p>
</details>

Press <kbd>Ctrl</kbd>+<kbd>C</kbd> to stop the collector.<br>Restart it with `gateway --resume`.

## Data flow

```mermaid
graph LR
  Sensor --> Gateway --> Archive
```

The drift model is $d(t) = d_0 e^{-kt}$, and in display form:

$$
\bar{h} = \frac{1}{n} \sum_{i=1}^{n} h_i
$$

## Error codes

Term
: Definition lists are not GitHub Markdown.

| Code | Meaning |
|---|---|
| `E100` | Sensor offline |
| `E210` | Calibration expired |

See the [Site B notes](../construction/site-b/notes.md) for where RH-07 is installed.
