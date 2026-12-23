--Live♥Do Abduction (eraOCG2 79697)
local s,id=c79697,79697
function s.initial_effect(c)
	--① No monsters: place 1 opp female monster face-up in your S/T Zone; lock to Live☆Twin SS
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.con)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
	--② Your End Phase: return self from GY to bottom of Deck -> banish 1 non-Live☆Twin female monster from your S/T Zone, gain LP = its DEF
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_REMOVE+CATEGORY_RECOVER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.epcon)
	e2:SetCost(s.epcost)
	e2:SetTarget(s.eptg)
	e2:SetOperation(s.epop)
	c:RegisterEffect(e2)
	--③ In GY, opp declares direct attack -> opp loses 200 LP, you gain 200 LP
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_ATTACK_ANNOUNCE)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCondition(s.feecon)
	e3:SetOperation(s.feeop)
	c:RegisterEffect(e3)
end
function s.con(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
end
function s.abfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and not c:IsForbidden()
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if e:GetHandler():IsLocation(LOCATION_HAND) then ft=ft-1 end
	if chk==0 then return ft>0 and Duel.IsExistingMatchingCard(s.abfilter,tp,0,LOCATION_MZONE,1,nil) end
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(function(e,sc) return not sc:IsSetCard(SET_LIVE_TWIN) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.abfilter,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e2=Effect.CreateEffect(c)
		e2:SetCode(EFFECT_CHANGE_TYPE)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e2:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		tc:RegisterEffect(e2)
		Era.SetStatus(tc,ERA_FLAG_RESTRAINED,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		Era.Trigger(c,"abduct",tc,0)
	end
end
function s.epcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function s.epcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToDeckAsCost() end
	Duel.SendtoDeck(e:GetHandler(),nil,SEQ_DECKBOTTOM,REASON_COST)
end
function s.rmfilter(c)
	return c:IsFaceup() and c:IsOriginalType(TYPE_MONSTER) and Era.IsFemale(c)
		and not c:IsSetCard(SET_LIVE_TWIN) and c:IsAbleToRemove()
end
function s.eptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.rmfilter,tp,LOCATION_SZONE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,tp,LOCATION_SZONE)
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local tc=Duel.SelectMatchingCard(tp,s.rmfilter,tp,LOCATION_SZONE,0,1,1,nil):GetFirst()
	if tc then
		local def=math.max(0,tc:GetTextDefense())
		if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 then
			if def>0 then Duel.Recover(tp,def,REASON_EFFECT) end
			-- JP 79697 L176-184: pass DEF (回復量) as counters for full-body assault intensity.
			Era.Trigger(e:GetHandler(),"dump",tc,def)
		end
	end
end
function s.feecon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker():IsControler(1-tp) and Duel.GetAttackTarget()==nil
end
function s.feeop(e,tp,eg,ep,ev,re,r,rp)
	Stage.Notify("duel:79695:fee",tp,79695,0,0)
	Duel.SetLP(1-tp,math.max(0,Duel.GetLP(1-tp)-200))
	Duel.Recover(tp,200,REASON_EFFECT)
end
