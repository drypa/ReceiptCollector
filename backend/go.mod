module receipt_collector

go 1.27.0

require (
	github.com/drypa/ReceiptCollector/api/inside v0.0.0-20260823130540-01f9edfb2cc4
	github.com/go-co-op/gocron v1.37.0
	github.com/goji/httpauth v0.0.0-20160601135302-2da839ab0f4d
	github.com/robfig/cron/v3 v3.0.1
	go.mongodb.org/mongo-driver v1.17.10
	golang.org/x/crypto v0.62.0
	google.golang.org/grpc v1.86.0
)

require (
	github.com/golang/snappy v1.0.0 // indirect
	github.com/google/uuid v1.6.0 // indirect
	github.com/klauspost/compress v1.21.0 // indirect
	github.com/montanaflynn/stats v0.16.2 // indirect
	github.com/xdg-go/scram v1.4.1 // indirect
	github.com/xdg-go/stringprep v1.0.5 // indirect
	github.com/youmark/pkcs8 v0.0.0-20240726163527-a2c0da244d78 // indirect
	go.uber.org/atomic v1.12.0 // indirect
	golang.org/x/net v0.65.0 // indirect
	golang.org/x/sync v0.25.0 // indirect
	golang.org/x/sys v0.51.0 // indirect
	golang.org/x/text v0.45.0 // indirect
	google.golang.org/genproto/googleapis/rpc v0.0.0-20261221170044-6871568f69e5 // indirect
	google.golang.org/protobuf v1.36.12 // indirect
)

replace github.com/drypa/ReceiptCollector/api/inside => ../api/inside
