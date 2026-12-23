module github.com/drypa/ReceiptCollector/bot

go 1.27.0

require (
	github.com/drypa/ReceiptCollector/api/inside v0.0.0-20260823130540-01f9edfb2cc4
	github.com/go-telegram-bot-api/telegram-bot-api v4.6.4+incompatible
	google.golang.org/grpc v1.86.0
)

require (
	github.com/technoweenie/multipartstreamer v1.0.1 // indirect
	golang.org/x/net v0.65.0 // indirect
	golang.org/x/sys v0.51.0 // indirect
	golang.org/x/text v0.45.0 // indirect
	google.golang.org/genproto/googleapis/rpc v0.0.0-20261221170044-6871568f69e5 // indirect
	google.golang.org/protobuf v1.36.12 // indirect
)

replace github.com/drypa/ReceiptCollector/api/inside => ../api/inside
