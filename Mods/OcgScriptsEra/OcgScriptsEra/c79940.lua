local s,id,T=c79940,79940,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.activate)
	T.effect(c,2,T.watch,EVENT_TO_GRAVE,LOCATION_FZONE,s.recover,function(e,tp) return T.canPlace(tp,LOCATION_GRAVE) end,T.sent)
end
function s.activate(e,tp)
	local zone=LOCATION_DECK+LOCATION_GRAVE
	if e:GetHandler():IsRelateToEffect(e) and T.canPlace(tp,zone) and Duel.SelectYesNo(tp,aux.Stringid(id,0))
		and T.place(tp,zone)>0 then Era.Trigger(e:GetHandler(),"nest",nil,500) end
end
function s.recover(e,tp)
	-- JP 79940 L209-278: distinct post-birth re-impregnation narration (counter 501 vs 500 on activation).
	if e:GetHandler():IsRelateToEffect(e) and T.place(tp,LOCATION_GRAVE)>0 then Era.Trigger(e:GetHandler(),"nest",nil,501) end
end
