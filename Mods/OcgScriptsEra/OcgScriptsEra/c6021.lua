-- Tea Party Filius Faction Nagisa
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	tr.tea(c)
	c:RegisterEffect(tr.effect(c,1,tr.trigger,EVENT_SPSUMMON_SUCCESS,nil,s.delay,nil,tr.fusionSummoned,tr.placeCost))
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD)
	e:SetCode(EFFECT_IMMUNE_EFFECT)
	e:SetRange(LOCATION_ONFIELD)
	e:SetTargetRange(LOCATION_MZONE,0)
	e:SetCondition(function(e) return tr.types(e:GetHandlerPlayer(),false)==3 end)
	e:SetTarget(function(e,tc) return tc:IsSetCard(Era.SET_TRINITY) end)
	e:SetValue(function(e,re) return re:IsActiveType(TYPE_SPELL) end)
	c:RegisterEffect(e)
	local h=tr.effect(c,3,tr.watch,EVENT_PHASE+PHASE_END,LOCATION_ONFIELD,s.look,nil,s.endphase,nil,0,false)
	h:SetCountLimit(1)
	c:RegisterEffect(h)
end
function s.delay(e,tp)
	local eff=Effect.CreateEffect(e:GetHandler())
	eff:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	eff:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
	eff:SetReset(RESET_PHASE+PHASE_STANDBY)
	eff:SetCountLimit(1)
	eff:SetOperation(s.resolve)
	Duel.RegisterEffect(eff,tp)
end
function s.revive(c,e,tp) return c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.resolve(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,s.revive,tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
		if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
	end
	Duel.Draw(tp,1,REASON_EFFECT)
	tr.fuse(e,tp,LOCATION_DECK)
end
function s.endphase(e,tp)
	return Duel.GetTurnPlayer()==tp and Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0
end
function s.look(e,tp)
	if e:GetHandler():IsRelateToEffect(e) then
		Duel.ConfirmCards(tp,Duel.GetFieldGroup(tp,0,LOCATION_HAND))
		Duel.ShuffleHand(1-tp)
	end
end
