local s,id,T=c99700,99700,Era.Tentacle
function s.initial_effect(c)
	T.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,nil,nil,nil,nil,false)
	T.single(c,EFFECT_QP_ACT_IN_NTPHAND)
	T.effect(c,1,T.forced,EVENT_BATTLE_DAMAGE,LOCATION_FZONE,s.breakPalace,nil,s.direct,nil,EFFECT_FLAG_DAMAGE_STEP,false)
	local search=Effect.CreateEffect(c)
	search:SetType(T.forced)
	search:SetRange(LOCATION_FZONE)
	search:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	search:SetCountLimit(1)
	search:SetCondition(function(e,tp) return Duel.GetTurnPlayer()~=tp end)
	search:SetOperation(function(e,tp) T.add(tp,s.trap,LOCATION_DECK) end)
	c:RegisterEffect(search)
	local rep=Effect.CreateEffect(c)
	rep:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	rep:SetCode(EFFECT_DESTROY_REPLACE)
	rep:SetTarget(s.replace)
	rep:SetOperation(s.pay)
	c:RegisterEffect(rep)
	T.aura(c,EFFECT_MUST_ATTACK,LOCATION_FZONE,LOCATION_MZONE,LOCATION_MZONE,function(e,tc) return Era.FemaleFilter(tc) end)
	T.aura(c,EFFECT_UPDATE_ATTACK,LOCATION_FZONE,LOCATION_MZONE,0,function(e,tc) return tc:IsRace(RACE_FIEND) end,s.boost)
	T.effect(c,6,EFFECT_TYPE_IGNITION,nil,LOCATION_FZONE,s.flood,
		function(e,tp) return Duel.IsExistingMatchingCard(Era.IsSeedbed,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,4,nil) end,
		nil,nil,nil,id+EFFECT_COUNT_CODE_DUEL)
end
function s.direct(e,tp,eg,ep,ev)
	local a=Duel.GetAttacker()
	return ep==tp and ev>0 and a and a:IsControler(1-tp) and not Duel.GetAttackTarget()
end
function s.breakPalace(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.Destroy(c,REASON_EFFECT)>0 then Duel.Draw(1-tp,2,REASON_EFFECT) end
end
function s.trap(c) return T.card(c) and c:IsType(TYPE_TRAP) and c:IsAbleToHand() end
function s.mat(c) return Era.IsSeedbed(c) and not c:IsStatus(STATUS_DESTROY_CONFIRMED) and c:IsAbleToGrave() end
function s.replace(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsFaceup() and c:IsLocation(LOCATION_FZONE) and not c:IsReason(REASON_REPLACE)
		and Duel.IsExistingMatchingCard(s.mat,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,c) end
	return Duel.SelectEffectYesNo(tp,c,96)
end
function s.pay(e,tp)
	local tc=T.select(tp,HINTMSG_TOGRAVE,s.mat,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,e:GetHandler()):GetFirst()
	if tc then Duel.SendtoGrave(tc,REASON_EFFECT+REASON_REPLACE) end
end
function s.boost(e)
	return Duel.GetMatchingGroupCount(T.monster,e:GetHandlerPlayer(),LOCATION_GRAVE,LOCATION_GRAVE,nil)*100
end
function s.flood(e,tp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Group.CreateGroup()
	for i=1,20 do g:AddCard(Duel.CreateToken(1-tp,199700)) end
	if Duel.SendtoDeck(g,1-tp,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
		Duel.ShuffleDeck(1-tp)
		Era.Trigger(e:GetHandler(),"palace_open",nil,1000)
	end
end
