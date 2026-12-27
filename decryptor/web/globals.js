import {Buffer} from 'buffer'
import process from 'process'
process.stdout=process.stderr={isTTY:false}
process.env.NO_COLOR='1'
export {Buffer, process}
