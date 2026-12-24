-- オーク前線基地
local s,id=GetID()
local O=Era.Orc
function s.initial_effect(c)
	local search=Effect.CreateEffect(c)
	search:SetDescription(aux.Stringid(id,0))
	search:SetType(EFFECT_TYPE_ACTIVATE)
	search:SetCode(EVENT_FREE_CHAIN)
	search:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND)
	search:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	search:SetTarget(s.searchTarget)
	search:SetOperation(s.search)
	c:RegisterEffect(search)
	local summon=Effect.CreateEffect(c)
	summon:SetDescription(aux.Stringid(id,1))
	summon:SetType(EFFECT_TYPE_IGNITION)
	summon:SetRange(LOCATION_SZONE)
	summon:SetCategory(CATEGORY_SUMMON)
	summon:SetCountLimit(1,id+100000+EFFECT_COUNT_CODE_OATH)
	summon:SetCondition(s.condition)
	summon:SetLabelObject(O.summonProcedure(c))
	summon:SetTarget(s.summonTarget)
	summon:SetOperation(s.summon)
	c:RegisterEffect(summon)
	local capture=Effect.CreateEffect(c)
	capture:SetDescription(aux.Stringid(id,2))
	capture:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	capture:SetRange(LOCATION_SZONE)
	capture:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP)
	capture:SetCode(EVENT_DESTROYED)
	capture:SetTarget(s.captureTarget)
	capture:SetOperation(s.capture)
	c:RegisterEffect(capture)
	-- JP warning ④ has no executable branch. ⑤ iterates the controller's
	-- existing Seedbags in slot order, including those placed by other cards.
	local finish=Effect.CreateEffect(c)
	finish:SetDescription(aux.Stringid(id,3))
	finish:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	finish:SetRange(LOCATION_SZONE)
	finish:SetCode(EVENT_PHASE+PHASE_END)
	finish:SetCountLimit(1,id+200000+EFFECT_COUNT_CODE_OATH)
	finish:SetCondition(s.hasSeedbag)
	finish:SetOperation(s.finish)
	c:RegisterEffect(finish)
end
function s.searchTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(O.searchable,tp,LOCATION_DECK,0,1,nil) end
	if Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		e:SetLabel(1)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	else e:SetLabel(0) end
end
function s.search(e,tp)
	if e:GetLabel()==0 or not e:GetHandler():IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,O.searchable,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
end
function s.condition(e,tp)
	return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil)
end
function s.summonable(tc,proc)
	return O.summonable(tc,proc) and not Duel.IsExistingMatchingCard(Card.IsCode,tc:GetControler(),
		LOCATION_MZONE+LOCATION_GRAVE,0,1,nil,tc:GetCode())
end
function s.summonTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.summonable,tp,LOCATION_HAND,0,1,nil,e:GetLabelObject()) end
	Duel.SetOperationInfo(0,CATEGORY_SUMMON,nil,1,tp,LOCATION_HAND)
end
function s.summon(e,tp)
	if e:GetHandler():IsRelateToEffect(e) then O.summon(e,tp,s.summonable) end
end
function s.destroyed(tc,tp)
	return tc:IsPreviousControler(1-tp) and tc:IsPreviousLocation(LOCATION_MZONE)
		and Era.IsFemale(tc) and Duel.IsExistingMatchingCard(Card.IsCode,tp,0,LOCATION_GRAVE,1,nil,tc:GetCode())
end
function s.captureTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and eg:IsExists(s.destroyed,1,nil,tp) end
	local g=eg:Filter(s.destroyed,nil,tp)
	if #g>1 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
		g=g:Select(tp,1,1,nil)
	end
	e:SetLabel(g:GetFirst():GetCode())
end
function s.capture(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsCode),tp,0,LOCATION_GRAVE,1,1,nil,e:GetLabel()):GetFirst()
	if not tc or not Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then return end
	local reset=RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET
	local kind=Effect.CreateEffect(tc)
	kind:SetType(EFFECT_TYPE_SINGLE)
	kind:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	kind:SetCode(EFFECT_CHANGE_TYPE)
	kind:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	kind:SetReset(reset)
	tc:RegisterEffect(kind)
	tc:RegisterFlagEffect(ERA_FLAG_SEEDBAG,reset,0,1)
	Era.SetStatus(tc,ERA_FLAG_NAKED)
	local touch=Effect.CreateEffect(tc)
	touch:SetType(EFFECT_TYPE_SINGLE)
	touch:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	touch:SetRange(LOCATION_SZONE)
	touch:SetReset(RESET_EVENT+RESETS_STANDARD)
	Era.ContinuousTouch(tc,touch)
	Era.Trigger(c,"capture",tc,0,nil,tp)
end
function s.seedbag(tc)
	return Era.IsSeedbag(tc) and Era.IsFemale(tc)
end
function s.hasSeedbag(e,tp)
	return Duel.IsExistingMatchingCard(s.seedbag,tp,LOCATION_SZONE,0,1,nil)
end
function s.finish(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	for i=0,4 do
		local tc=Duel.GetFieldCard(tp,LOCATION_SZONE,i)
		if tc and s.seedbag(tc) then Era.Trigger(c,"endPhase",tc,0,nil,tp) end
	end
end
