--バクテリアン・テンタクル (Bacterian Tentacle)
local s,id=GetID()
function s.initial_effect(c)
	local die=Effect.CreateEffect(c)
	die:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	die:SetRange(LOCATION_SZONE)
	die:SetCode(EVENT_ATTACK_ANNOUNCE)
	die:SetCategory(CATEGORY_DICE)
	die:SetCondition(function(_,tp) return Duel.GetAttacker():IsControler(1-tp) end)
	die:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return true end
		Duel.SetOperationInfo(0,CATEGORY_DICE,nil,0,tp,1)
	end)
	die:SetOperation(function(_,tp)
		if Duel.TossDice(tp,1)<=2 then Duel.NegateAttack() end
	end)
	c:RegisterEffect(die)
	local wrap=Effect.CreateEffect(c)
	wrap:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	wrap:SetRange(LOCATION_MZONE)
	wrap:SetCode(EVENT_ATTACK_ANNOUNCE)
	wrap:SetCategory(CATEGORY_EQUIP)
	wrap:SetCondition(function(e,tp)
		local a,b=Duel.GetAttacker(),Duel.GetAttackTarget()
		local other=a==c and b or (b==c and a)
		if not other or not Era.FemaleFilter(other) then return false end
		e:SetLabel(other:GetCode())
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
	end)
	wrap:SetOperation(s.wrap)
	c:RegisterEffect(wrap)
	for _,code in ipairs({EFFECT_UPDATE_ATTACK,EFFECT_UPDATE_DEFENSE}) do
		local stat=Effect.CreateEffect(c)
		stat:SetType(EFFECT_TYPE_FIELD)
		stat:SetCode(code)
		stat:SetRange(LOCATION_ONFIELD)
		stat:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
		stat:SetCondition(function(e)
			return Duel.IsExistingMatchingCard(function(tc)
				return tc:IsFaceup() and tc:IsCode(id)
			end,e:GetHandlerPlayer(),LOCATION_ONFIELD,0,2,nil)
		end)
		stat:SetValue(-300)
		c:RegisterEffect(stat)
	end
	for _,phase in ipairs({PHASE_BATTLE_START,PHASE_MAIN2,PHASE_END}) do
		local react=Effect.CreateEffect(c)
		react:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		react:SetRange(LOCATION_SZONE)
		react:SetCode(EVENT_PHASE_START+phase)
		react:SetOperation(s.react)
		c:RegisterEffect(react)
	end
end
function s.wrap(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=Duel.SelectMatchingCard(tp,function(m)
		return m:IsFaceup() and m:IsCode(e:GetLabel())
	end,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if tc and Duel.Equip(tp,c,tc) then
		local limit=Effect.CreateEffect(c)
		limit:SetType(EFFECT_TYPE_SINGLE)
		limit:SetCode(EFFECT_EQUIP_LIMIT)
		limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		limit:SetValue(function(_,m) return m==tc end)
		limit:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(limit)
	end
end
function s.react(e,tp)
	local c=e:GetHandler()
	local tc=c:GetEquipTarget()
	if not tc or c:IsDisabled() then return end
	-- Queen of the Sealed Toys repeats reactions of all cards on its field.
	local extra=Duel.GetMatchingGroupCount(function(q)
		return q:IsFaceup() and q:IsCode(39607) and not q:IsDisabled()
	end,tp,LOCATION_MZONE,0,nil)
	for i=1,1+extra do Era.Trigger(c,"tentacle_caress",tc,tc:IsRace(RACE_MACHINE) and 200 or 100) end
end
