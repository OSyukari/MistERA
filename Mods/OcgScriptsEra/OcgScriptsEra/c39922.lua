-- バーサークチョッパー・オーク
local s,id=GetID()
function s.initial_effect(c)
	Era.Orc.mainDeck(c,id)
	local power=Effect.CreateEffect(c)
	power:SetDescription(aux.Stringid(id,1))
	power:SetCategory(CATEGORY_ATKCHANGE)
	power:SetType(EFFECT_TYPE_QUICK_O)
	power:SetRange(LOCATION_MZONE)
	power:SetCode(EVENT_PRE_DAMAGE_CALCULATE)
	power:SetCountLimit(1,id)
	power:SetCondition(s.condition)
	power:SetOperation(s.double)
	c:RegisterEffect(power)
	local fight=Effect.CreateEffect(c)
	fight:SetDescription(aux.Stringid(id,2))
	fight:SetType(EFFECT_TYPE_QUICK_O)
	fight:SetRange(LOCATION_MZONE)
	fight:SetCode(EVENT_FREE_CHAIN)
	fight:SetCountLimit(1,id+100000)
	fight:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	fight:SetCondition(function() return Duel.IsMainPhase() end)
	fight:SetTarget(s.target)
	fight:SetOperation(s.fight)
	c:RegisterEffect(fight)
end
function s.condition(e)
	local tc=e:GetHandler():GetBattleTarget()
	return tc and Era.IsFemale(tc)
end
function s.double(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetCode(EFFECT_SET_ATTACK_FINAL)
	atk:SetValue(c:GetAttack()*2)
	atk:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_DAMAGE_CAL)
	c:RegisterEffect(atk)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(aux.TRUE,tp,LOCATION_MZONE,LOCATION_MZONE,1,e:GetHandler()) end
end
function s.fight(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	-- The ERB accepts either side. This isn't an attack declaration.
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATTACKTARGET)
	local tc=Duel.SelectMatchingCard(tp,aux.TRUE,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,c):GetFirst()
	if tc and not tc:IsImmuneToEffect(e) then Duel.CalculateDamage(c,tc) end
end
