--子鬼群れの淫画 / 哥布林群之淫画 / Painting of the Goblin Horde
local s,id=GetID()
function s.initial_effect(c)
	--① Activate from Hand/SZone to Special Summon self as Effect Monster (Warrior/EARTH/Lv3/1500/0)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--① (GY ignition) If you control "Museum of Lewd Painting Memories" and opponent controls a face-up female monster
	local e1g=Effect.CreateEffect(c)
	e1g:SetDescription(aux.Stringid(id,0))
	e1g:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1g:SetType(EFFECT_TYPE_IGNITION)
	e1g:SetRange(LOCATION_GRAVE)
	e1g:SetCountLimit(1,id)
	e1g:SetCondition(s.gyspcon)
	e1g:SetTarget(s.sptg)
	e1g:SetOperation(s.spop)
	c:RegisterEffect(e1g)
	--② Main Phase: equip 1 opponent's face-up female monster with ATK <= total ATK of your "Painting" monsters
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.eqcon)
	e2:SetTarget(s.eqtg)
	e2:SetOperation(s.eqop)
	c:RegisterEffect(e2)
end
function s.canSummon(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,id,SET_ERA_PAINTING,TYPE_MONSTER+TYPE_EFFECT,1500,0,3,RACE_WARRIOR,ATTRIBUTE_EARTH)
end
function s.gyspcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79700) end,tp,LOCATION_FZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and Era.IsFemale(tc) end,tp,0,LOCATION_MZONE,1,nil)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.canSummon(tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not s.canSummon(tp) then return end
	c:AddMonsterAttribute(TYPE_EFFECT,ATTRIBUTE_EARTH,RACE_WARRIOR,3,1500,0)
	Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)
end
function s.totalAtk(tp)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_ERA_PAINTING) end,tp,LOCATION_MZONE,0,nil)
	return g:GetSum(Card.GetAttack)
end
function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return not c:GetEquipGroup():IsExists(Card.IsOriginalType,1,nil,TYPE_MONSTER)
end
function s.eqfilter(tc,maxatk)
	return tc:IsFaceup() and Era.IsFemale(tc) and tc:IsAttackBelow(maxatk) and tc:IsAbleToChangeControler()
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local maxatk=s.totalAtk(tp)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.eqfilter,tp,0,LOCATION_MZONE,1,nil,maxatk) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,1-tp,LOCATION_MZONE)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	if c:GetEquipGroup():IsExists(Card.IsOriginalType,1,nil,TYPE_MONSTER) then return end
	local maxatk=s.totalAtk(tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=Duel.SelectMatchingCard(tp,s.eqfilter,tp,0,LOCATION_MZONE,1,1,nil,maxatk):GetFirst()
	if not tc then return end
	local name,origin,owner=tc:GetCode(),Era.OriginCode(tc),Era.OriginOwner(tc)
	if Duel.Equip(tp,tc,c,true) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EQUIP_LIMIT)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		e1:SetValue(function(e,ec) return ec==e:GetOwner() end)
		tc:RegisterEffect(e1)
		local reset=RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE
		Era.SetOrigin(c,origin,owner,reset)
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_ADD_CODE)
		e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e2:SetValue(name)
		e2:SetReset(reset)
		c:RegisterEffect(e2)
		Era.Trigger(c,"painting_capture",tc,300)
	end
end
