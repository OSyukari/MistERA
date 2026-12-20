--139614 寄生淫虫パラサイド (Lewd Parasite Paracide)
local s,id=GetID()
function s.initial_effect(c)
	--Treated as "Parasite Paracide" (27911549)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_CODE)
	e0:SetRange(LOCATION_ALL)
	e0:SetValue(27911549)
	c:RegisterEffect(e0)
	--① Mandatory while in MZone/S&T: when "Parasite Paracide" (27911549) or "Needle Burrower" (98162242) activates an effect -> fire pleasure damage event
	local e0b=Effect.CreateEffect(c)
	e0b:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e0b:SetCode(EVENT_CHAINING)
	e0b:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e0b:SetCondition(s.actcon)
	e0b:SetOperation(s.actop)
	c:RegisterEffect(e0b)
	--② Mandatory when added from Deck to hand: place face-up in S&T Zone + fire parasite_draw
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e1:SetCode(EVENT_TO_HAND)
	e1:SetCondition(s.plcon)
	e1:SetOperation(s.plop)
	c:RegisterEffect(e1)
	--③ Mandatory while face-up in S&T Zone (not equipped): when controller Special Summons a non-Insect monster, equip self to 1 face-up non-Insect monster they control
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCondition(s.eqcon)
	e2:SetOperation(s.eqop)
	c:RegisterEffect(e2)
	--④ Mandatory when sent to GY: shuffle all 139614 in GY back into Deck
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_TODECK)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetOperation(s.tdop)
	c:RegisterEffect(e3)
	--⑤ Cannot be targeted by opponent's card effects
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE)
	e4:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e4:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e4:SetRange(LOCATION_ONFIELD)
	e4:SetValue(aux.tgoval)
	c:RegisterEffect(e4)
	--Equipped effects: equipped monster becomes Insect; if not "Parasite", effects negated and cannot attack
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_EQUIP)
	e5:SetCode(EFFECT_CHANGE_RACE)
	e5:SetValue(RACE_INSECT)
	c:RegisterEffect(e5)
	local e6=Effect.CreateEffect(c)
	e6:SetType(EFFECT_TYPE_EQUIP)
	e6:SetCode(EFFECT_DISABLE)
	e6:SetCondition(s.nonparacon)
	c:RegisterEffect(e6)
	local e7=Effect.CreateEffect(c)
	e7:SetType(EFFECT_TYPE_EQUIP)
	e7:SetCode(EFFECT_CANNOT_ATTACK)
	e7:SetCondition(s.nonparacon)
	c:RegisterEffect(e7)
end

function s.actcon(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	return rc and rc~=e:GetHandler() and rc:IsCode(27911549,98162242)
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	Era.Trigger(e:GetHandler(),"parasite_draw",nil,0,e:GetHandler())
end

function s.plcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_DECK)
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		Duel.MoveToField(c,tp,tp,LOCATION_SZONE,POS_FACEUP,true)
		local e1=Effect.CreateEffect(c)
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		c:RegisterEffect(e1)
		Era.Trigger(c,"parasite_draw",nil,0,c)
	end
end

function s.noninsect(c)
	return c:IsFaceup() and not c:IsRace(RACE_INSECT)
end
function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:GetEquipTarget()==nil and eg:IsExists(function(tc) return tc:IsControler(tp) and s.noninsect(tc) end,1,nil)
end
function s.eqlimit(e,c)
	return e:GetLabelObject()==c
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not (c:IsRelateToEffect(e) and c:IsFaceup()) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=Duel.SelectMatchingCard(tp,s.noninsect,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if tc and Duel.Equip(tp,c,tc,true) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EQUIP_LIMIT)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetValue(s.eqlimit)
		e1:SetLabelObject(tc)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e1)
	end
end

function s.tdop(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(Card.IsCode,tp,LOCATION_GRAVE,0,nil,id)
	if #g>0 then
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end

function s.nonparacon(e)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and not ec:IsSetCard(SET_PARASITE)
end
