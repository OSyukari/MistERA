--ゴブリンズ・クラウド (Goblin's Crowd)
function c59651.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,1,3,c59651.lcheck)
	--① Your Main Phase (HOPT): SS 2 Level <=4 Goblins from GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,59651)
	e1:SetTarget(c59651.sptg)
	e1:SetOperation(c59651.spop)
	c:RegisterEffect(e1)
	--② While you control another Goblin: opp cannot target this for attacks or effects
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetCode(EFFECT_CANNOT_BE_BATTLE_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCondition(c59651.protcon)
	e2:SetValue(aux.imval1)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2b:SetValue(aux.tgoval)
	c:RegisterEffect(e2b)
	--③ Either End Phase (HOPT): equip 1 opp female from field/GY; copy its ATK/DEF, destroy equip instead of this
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_EQUIP)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,59651+100)
	e3:SetTarget(c59651.eqtg)
	e3:SetOperation(c59651.eqop)
	c:RegisterEffect(e3)
	--G1: recurring End Phase reaction (JP L192-207) for all equipped captives
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(c59651.reactop)
	c:RegisterEffect(e4)
end
function c59651.lcheck(g,lc)
	return g:IsExists(Card.IsLinkCode,1,nil,59650)
end
function c59651.spfilter(c,e,tp)
	return Era.IsGoblin(c) and c:IsLevelBelow(4) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c59651.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return not Duel.IsPlayerAffectedByEffect(tp,59822133)
		and Duel.GetLocationCount(tp,LOCATION_MZONE)>=2
		and Duel.IsExistingMatchingCard(c59651.spfilter,tp,LOCATION_GRAVE,0,2,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,2,tp,LOCATION_GRAVE)
end
function c59651.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.IsPlayerAffectedByEffect(tp,59822133) or Duel.GetLocationCount(tp,LOCATION_MZONE)<2 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59651.spfilter),tp,LOCATION_GRAVE,0,2,2,nil,e,tp)
	if #g==2 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c59651.protcon(e)
	local c=e:GetHandler()
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and Era.IsGoblin(tc) end,c:GetControler(),LOCATION_MZONE,0,1,c)
end
function c59651.eqfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and Era.IsFemale(c)
end
function c59651.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c59651.eqfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,1-tp,LOCATION_MZONE+LOCATION_GRAVE)
end
function c59651.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59651.eqfilter),tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil)
	local tc=g:GetFirst()
	if tc and Duel.Equip(tp,tc,c,false) then
		local atk=math.max(0,tc:GetTextAttack())
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_OWNER_RELATE)
		e1:SetCode(EFFECT_EQUIP_LIMIT)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		e1:SetValue(c59651.eqlimit)
		tc:RegisterEffect(e1)
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_EQUIP)
		e2:SetCode(EFFECT_SET_ATTACK)
		e2:SetValue(atk)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e2)
		local e3=Effect.CreateEffect(c)
		e3:SetType(EFFECT_TYPE_EQUIP)
		e3:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
		e3:SetCode(EFFECT_DESTROY_SUBSTITUTE)
		e3:SetValue(c59651.repval)
		e3:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e3)
		tc:RegisterFlagEffect(59651,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,0,1)
		Era.Trigger(c,"equip",tc)
	end
end
function c59651.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	for fc in aux.Next(c:GetEquipGroup()) do
		if (fc:GetOriginalType()&TYPE_MONSTER)~=0 and Era.FemaleFilter(fc) and fc:GetFlagEffect(59651)==0 then
			Era.Trigger(c,"equip",fc)
		end
	end
end
function c59651.eqlimit(e,c)
	return e:GetOwner()==c
end
function c59651.repval(e,re,r,rp)
	return bit.band(r,REASON_BATTLE+REASON_EFFECT)~=0
end
